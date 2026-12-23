using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SpecialsOrderGuard.Configuration;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Services;

/// <summary>
/// Fortschrittsmeldung eines Scans.
/// </summary>
/// <param name="Percent">Fortschritt in Prozent.</param>
/// <param name="Message">Aktueller Schritt.</param>
public sealed record ScanProgress(double Percent, string Message);

/// <summary>
/// Orchestriert den 3-Phasen-Workflow: sammeln, pruefen, planen - und optional anwenden.
/// </summary>
public sealed class SpecialsOrderGuardEngine
{
    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly SeriesScanner _scanner;
    private readonly PlacementResolver _resolver;
    private readonly SpecialsOrderGuardApplier _applier;
    private readonly ILogger<SpecialsOrderGuardEngine> _logger;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="SpecialsOrderGuardEngine"/>-Klasse.
    /// </summary>
    /// <param name="scanner">Der Serien-Scanner.</param>
    /// <param name="resolver">Der Positions-Resolver.</param>
    /// <param name="applier">Der Applier.</param>
    /// <param name="logger">Der Logger.</param>
    public SpecialsOrderGuardEngine(
        SeriesScanner scanner,
        PlacementResolver resolver,
        SpecialsOrderGuardApplier applier,
        ILogger<SpecialsOrderGuardEngine> logger)
    {
        _scanner = scanner;
        _resolver = resolver;
        _applier = applier;
        _logger = logger;
    }

    /// <summary>
    /// Fuehrt einen kompletten Analyse-Durchlauf aus.
    /// </summary>
    /// <param name="seriesIds">Optionale Einschraenkung auf bestimmte Serien.</param>
    /// <param name="dryRun">Ob es ein DryRun ist.</param>
    /// <param name="progress">Fortschrittsmeldungen.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Der Scanbericht.</returns>
    public async Task<ScanReport> AnalyzeAsync(
        IReadOnlyCollection<string>? seriesIds,
        bool dryRun,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var configuration = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        var stopwatch = Stopwatch.StartNew();

        progress?.Report(new ScanProgress(2d, "Sammle Bibliotheken und Serien \u2026"));

        var analyses = _scanner.Collect(configuration, seriesIds, cancellationToken);

        var report = new ScanReport
        {
            ScanId = Guid.NewGuid().ToString("N"),
            GeneratedAt = DateTimeOffset.UtcNow,
            DryRun = dryRun
        };

        var extras = new ExtrasFilter(configuration.IgnoreExtras, configuration.ExtrasIgnoreRegex);
        var index = 0;

        foreach (var analysis in analyses)
        {
            cancellationToken.ThrowIfCancellationRequested();
            index++;

            var percent = 5d + (85d * index / Math.Max(1, analyses.Count));
            progress?.Report(new ScanProgress(percent, $"Analysiere {analysis.SeriesName}"));

            var options = EffectiveSeriesOptions.From(configuration, analysis.SeriesId);
            analysis.Options = options;

            if (analysis.Status == SeriesStatus.Skipped)
            {
                report.Series.Add(BuildSeriesReport(analysis, null, dryRun, configuration));
                continue;
            }

            try
            {
                await _resolver.ResolveAsync(analysis, configuration, options, cancellationToken).ConfigureAwait(false);

                var integrityOptions = new IntegrityOptions
                {
                    Policy = options.Policy,
                    MinimumFileSizeBytes = options.MinimumFileSizeBytes,
                    RuntimeTolerancePercent = options.RuntimeTolerancePercent,
                    RequireOverview = configuration.RequireOverview,
                    RequirePremiereDate = configuration.RequirePremiereDate,
                    Extras = extras,
                    AiConfidenceThreshold = options.AiConfidenceThreshold
                };

                var integrity = IntegrityChecker.Evaluate(analysis, integrityOptions);
                analysis.Issues.AddRange(integrity.Issues);
                analysis.Status = integrity.Status;
                analysis.EligibleForApply = integrity.EligibleForApply;

                var plan = PlacementPlanner.BuildPlan(
                    analysis,
                    configuration.NormalizeSpecialSortNames,
                    options.Policy == PlacementPolicy.VerifiedOnly ? integrity.BlockedSpecialIds : null);

                analysis.Plan = plan;

                report.Series.Add(BuildSeriesReport(analysis, integrity, dryRun, configuration));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Analyse der Serie {Series} fehlgeschlagen.", analysis.SeriesName);
                analysis.Status = SeriesStatus.Error;
                analysis.Issues.Add(new IntegrityIssue
                {
                    Code = IssueCodes.ProviderUnavailable,
                    Severity = IssueSeverity.Error,
                    IsBlocking = true,
                    Message = $"Analyse fehlgeschlagen: {ex.Message}"
                });
                report.Series.Add(BuildSeriesReport(analysis, null, dryRun, configuration));
            }
        }

        report.DurationSeconds = Math.Round(stopwatch.Elapsed.TotalSeconds, 2);
        BuildSummary(report);

        progress?.Report(new ScanProgress(100d, "Fertig."));

        SaveReport(report);
        return report;
    }

    /// <summary>
    /// Wendet einen Bericht an.
    /// </summary>
    /// <param name="report">Der Bericht.</param>
    /// <param name="force">Erzwingt das Schreiben trotz DryRun.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Das Ergebnis.</returns>
    public Task<ApplyResult> ApplyAsync(ScanReport report, bool force, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);

        var configuration = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        return _applier.ApplyAsync(report, configuration, force, cancellationToken);
    }

    /// <summary>
    /// Speichert den Bericht auf der Platte.
    /// </summary>
    /// <param name="report">Der Bericht.</param>
    public void SaveReport(ScanReport report)
    {
        var path = Plugin.Instance?.ReportFilePath;
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            File.WriteAllText(path!, JsonSerializer.Serialize(report, ReportJsonOptions));
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Bericht konnte nicht gespeichert werden.");
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Bericht konnte nicht gespeichert werden.");
        }
    }

    /// <summary>
    /// Laedt den zuletzt gespeicherten Bericht.
    /// </summary>
    /// <returns>Der Bericht oder <c>null</c>.</returns>
    public ScanReport? LoadLastReport()
    {
        var path = Plugin.Instance?.ReportFilePath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var raw = File.ReadAllText(path!);
            return JsonSerializer.Deserialize<ScanReport>(raw, ReportJsonOptions);
        }
        catch (IOException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static SeriesReport BuildSeriesReport(
        SeriesAnalysis analysis,
        IntegrityResult? integrity,
        bool dryRun,
        PluginConfiguration configuration)
    {
        var plan = analysis.Plan;
        var blocked = integrity?.BlockedSpecialIds ?? new HashSet<string>(StringComparer.Ordinal);
        var strictHold = analysis.Options.Policy == PlacementPolicy.StrictAllComplete
                         && integrity is not null
                         && !integrity.EligibleForApply;

        var report = new SeriesReport
        {
            SeriesId = analysis.SeriesId,
            SeriesName = analysis.SeriesName,
            SeriesPath = analysis.SeriesPath,
            LibraryId = analysis.LibraryId,
            LibraryName = analysis.LibraryName,
            Status = analysis.Status.ToString(),
            StatusLabel = StatusTable.Label(analysis.Status),
            StatusTone = StatusTable.Tone(analysis.Status),
            Policy = StatusTable.PolicyLabel(analysis.Options.Policy),
            DryRun = dryRun,
            HasOverride = analysis.Options.HasOverride,
            RegularEpisodeCount = analysis.RegularEpisodes.Count,
            LocalSpecialCount = analysis.Specials.Count,
            ExpectedSpecialCount = analysis.ExpectedSpecials.Count,
            IntegratedSpecialCount = analysis.ExpectedSpecials.Count(e => e.IntegratedSlot is not null),
            UnassignedEpisodeCount = analysis.UnassignedEpisodes.Count,
            PlannedChangeCount = plan?.ChangeCount ?? 0,
            Notes = analysis.Notes.ToList()
        };

        foreach (var unassigned in analysis.UnassignedEpisodes)
        {
            report.UnassignedEpisodes.Add(new UnassignedEpisodeEntry
            {
                Title = unassigned.Title,
                Path = unassigned.Path,
                Guess = unassigned.DescribeGuess(),
                Reason = unassigned.Reason
            });
        }

        foreach (var expected in analysis.ExpectedSpecials)
        {
            if (expected.IntegratedSlot is not EpisodeSlot slot)
            {
                continue;
            }

            report.IntegratedSpecials.Add(new IntegratedSpecialEntry
            {
                Title = expected.Title,
                SeasonEpisode = slot.ToString(),
                Reason = expected.IntegratedReason
            });
        }

        foreach (var issue in analysis.Issues)
        {
            report.Issues.Add(new IssueReportEntry
            {
                Code = issue.Code,
                Severity = issue.Severity.ToString(),
                IsBlocking = issue.IsBlocking,
                Message = issue.Message,
                ItemId = issue.ItemId,
                ItemTitle = issue.ItemTitle
            });
        }

        var planned = plan?.Specials.ToDictionary(p => p.Id, StringComparer.Ordinal)
                      ?? new Dictionary<string, PlannedSpecial>(StringComparer.Ordinal);

        foreach (var special in analysis.Specials)
        {
            planned.TryGetValue(special.Id, out var plannedSpecial);

            var action = "held";
            var willChange = false;

            if (plannedSpecial is not null)
            {
                if (strictHold || blocked.Contains(special.Id))
                {
                    action = "held";
                }
                else if (!plannedSpecial.ChangesSomething)
                {
                    action = "unchanged";
                }
                else
                {
                    action = "planned";
                    willChange = true;
                }
            }
            else if (special.IsIgnored)
            {
                action = "skipped";
            }

            report.Specials.Add(new SpecialReportEntry
            {
                Id = special.Id,
                Title = special.Title,
                SeasonEpisode = special.SeasonNumber is int season && special.EpisodeNumber is int number
                    ? $"S{season:D2}E{number:D2}"
                    : null,
                Path = special.Path,
                PlannedIndexNumber = plannedSpecial?.IndexNumber,
                PlannedSortName = plannedSpecial?.SortName,
                Position = special.HasPlacement ? special.ResolvedPlacement.Describe() : null,
                AirsBeforeSeasonNumber = special.HasPlacement ? special.ResolvedPlacement.AirsBeforeSeasonNumber : null,
                AirsBeforeEpisodeNumber = special.HasPlacement ? special.ResolvedPlacement.AirsBeforeEpisodeNumber : null,
                AirsAfterSeasonNumber = special.HasPlacement ? special.ResolvedPlacement.AirsAfterSeasonNumber : null,
                Source = special.Origin.ToString(),
                SourceLabel = StatusTable.SourceLabel(special.Origin),
                Confidence = special.HasPlacement ? Math.Round(special.ResolvedConfidence, 2) : null,
                Reasoning = special.AiReasoning ?? special.LocalSource,
                Action = action,
                WillChange = willChange,
                RuntimeMinutes = StatusTable.ToMinutes(special.ActualRuntimeTicks),
                ExpectedRuntimeMinutes = StatusTable.ToMinutes(special.ExpectedRuntimeTicks),
                FileSizeMb = special.FileSizeBytes is long size ? Math.Round(size / 1048576d, 1) : null
            });
        }

        if (plan is not null)
        {
            report.PlaybackOrder = PlaybackOrderFormatter.Format(analysis.RegularEpisodes, plan.Specials);
        }

        if (!string.IsNullOrWhiteSpace(configuration.MetadataLanguage))
        {
            report.Notes.Add($"Metadaten-Sprache: {configuration.MetadataLanguage}");
        }

        return report;
    }

    private static void BuildSummary(ScanReport report)
    {
        var summary = report.Summary;

        foreach (var series in report.Series)
        {
            summary.SeriesTotal++;

            switch (series.Status)
            {
                case nameof(SeriesStatus.CompleteSorted):
                    summary.SeriesSorted++;
                    break;
                case nameof(SeriesStatus.CompleteDryRunReady):
                    summary.SeriesDryRunReady++;
                    break;
                case nameof(SeriesStatus.HoldIncomplete):
                    summary.SeriesHold++;
                    break;
                case nameof(SeriesStatus.WarningRuntimeMismatch):
                    summary.SeriesWarning++;
                    break;
                case nameof(SeriesStatus.ConflictAiUncertain):
                    summary.SeriesConflict++;
                    break;
                case nameof(SeriesStatus.NoSpecials):
                    summary.SeriesNoSpecials++;
                    break;
                case nameof(SeriesStatus.Skipped):
                    summary.SeriesSkipped++;
                    break;
                case nameof(SeriesStatus.Error):
                    summary.SeriesError++;
                    break;
            }

            summary.SpecialsPlanned += series.Specials.Count(s => s.Action is "planned" or "unchanged");
            summary.SpecialsApplied += series.Specials.Count(s => s.WillChange);
            summary.SpecialsMissing += series.Issues.Count(i => string.Equals(i.Code, IssueCodes.MissingSpecial, StringComparison.Ordinal));
            summary.IssueCount += series.Issues.Count;
        }
    }
}
