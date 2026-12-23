using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Optionen der Vollstaendigkeits- und Integritaetspruefung (Phase 2).
/// </summary>
public sealed class IntegrityOptions
{
    /// <summary>Gets or sets die Mindestdateigroesse in Bytes.</summary>
    public long MinimumFileSizeBytes { get; set; } = 10L * 1024 * 1024;

    /// <summary>Gets or sets die erlaubte Laufzeitabweichung in Prozent.</summary>
    public double RuntimeTolerancePercent { get; set; } = 25d;

    /// <summary>Gets or sets a value indicating whether ein Overview Pflicht ist.</summary>
    public bool RequireOverview { get; set; }

    /// <summary>Gets or sets a value indicating whether ein PremiereDate Pflicht ist.</summary>
    public bool RequirePremiereDate { get; set; }

    /// <summary>Gets or sets der Extras-Filter.</summary>
    public ExtrasFilter Extras { get; set; } = ExtrasFilter.Disabled();

    /// <summary>Gets or sets die Policy.</summary>
    public PlacementPolicy Policy { get; set; } = PlacementPolicy.StrictAllComplete;

    /// <summary>Gets or sets a value indicating whether Duplikate gemeldet werden.</summary>
    public bool DetectDuplicates { get; set; } = true;

    /// <summary>Gets or sets der KI-Schwellenwert.</summary>
    public double AiConfidenceThreshold { get; set; } = 0.8d;
}

/// <summary>
/// Ergebnis der Integritaetspruefung einer Serie.
/// </summary>
public sealed class IntegrityResult
{
    /// <summary>Gets die Befunde.</summary>
    public List<IntegrityIssue> Issues { get; } = new();

    /// <summary>Gets or sets der abgeleitete Status.</summary>
    public SeriesStatus Status { get; set; } = SeriesStatus.NotAnalyzed;

    /// <summary>Gets or sets a value indicating whether die Serie angewendet werden darf.</summary>
    public bool EligibleForApply { get; set; }

    /// <summary>Gets or sets a value indicating whether mindestens ein Laufzeitproblem vorliegt.</summary>
    public bool HasRuntimeMismatch { get; set; }

    /// <summary>Gets or sets a value indicating whether mindestens eine KI-Position unsicher war.</summary>
    public bool HasAiUncertainty { get; set; }

    /// <summary>Gets or sets a value indicating whether Dateien ohne Staffel-/Episodenzuordnung gefunden wurden.</summary>
    public bool HasUnassignedEpisodes { get; set; }

    /// <summary>Gets or sets die Anzahl der erwarteten Specials, die bereits in einer Staffel stecken.</summary>
    public int IntegratedSpecialCount { get; set; }

    /// <summary>Gets die IDs der Specials, die nicht angewendet werden duerfen.</summary>
    public HashSet<string> BlockedSpecialIds { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Phase 2: Vollstaendigkeits- und Integritaetspruefung. Reine Logik ohne Jellyfin-Abhaengigkeiten.
/// </summary>
public static class IntegrityChecker
{
    /// <summary>
    /// Prueft eine vollstaendig angereicherte Serienanalyse.
    /// </summary>
    /// <param name="analysis">Die Serienanalyse (Provider + lokale Daten bereits aufgeloest).</param>
    /// <param name="options">Die Pruefoptionen.</param>
    /// <returns>Das Pruefergebnis.</returns>
    public static IntegrityResult Evaluate(SeriesAnalysis analysis, IntegrityOptions options)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(options);

        var result = new IntegrityResult();

        CheckSpecials(analysis, options, result);
        CheckExpectedSpecials(analysis, options, result);
        CheckUnassignedEpisodes(analysis, result);

        if (options.DetectDuplicates)
        {
            CheckDuplicates(analysis, result);
        }

        CheckEpisodeGaps(analysis, result);

        result.Status = DeriveStatus(analysis, result, options);
        result.EligibleForApply = result.Status is SeriesStatus.CompleteDryRunReady or SeriesStatus.CompleteSorted;

        if (options.Policy == PlacementPolicy.VerifiedOnly)
        {
            result.EligibleForApply = analysis.Specials.Any(s =>
                !s.IsIgnored && s.HasPlacement && !result.BlockedSpecialIds.Contains(s.Id));
        }

        return result;
    }

    private static void CheckSpecials(SeriesAnalysis analysis, IntegrityOptions options, IntegrityResult result)
    {
        foreach (var special in analysis.Specials)
        {
            if (special.IsIgnored)
            {
                result.Issues.Add(new IntegrityIssue
                {
                    Code = IssueCodes.UnmatchedLocal,
                    Severity = IssueSeverity.Info,
                    IsBlocking = false,
                    ItemId = special.Id,
                    ItemTitle = special.Title,
                    Message = "Item wurde durch Allow-/Ausschlussregeln uebersprungen."
                });
                continue;
            }

            var blockers = 0;

            if (!special.IsReadable)
            {
                result.Issues.Add(new IntegrityIssue
                {
                    Code = IssueCodes.UnreadableFile,
                    Severity = IssueSeverity.Error,
                    IsBlocking = true,
                    ItemId = special.Id,
                    ItemTitle = special.Title,
                    Message = $"Datei ist nicht lesbar: {special.Path ?? special.Title}"
                });
                blockers++;
            }

            if (special.FileSizeBytes is long size
                && options.MinimumFileSizeBytes > 0
                && size < options.MinimumFileSizeBytes)
            {
                result.Issues.Add(new IntegrityIssue
                {
                    Code = IssueCodes.FileTooSmall,
                    Severity = IssueSeverity.Error,
                    IsBlocking = true,
                    ItemId = special.Id,
                    ItemTitle = special.Title,
                    Message = string.Format(
                        CultureInfo.InvariantCulture,
                        "Dateigroesse {0:F1} MB liegt unter der Mindestgroesse von {1:F1} MB.",
                        size / 1048576d,
                        options.MinimumFileSizeBytes / 1048576d)
                });
                blockers++;
            }

            if (!special.HasVideoStream)
            {
                result.Issues.Add(new IntegrityIssue
                {
                    Code = IssueCodes.NoVideoStream,
                    Severity = IssueSeverity.Error,
                    IsBlocking = true,
                    ItemId = special.Id,
                    ItemTitle = special.Title,
                    Message = "Kein Video-Stream in der Mediendatei gefunden."
                });
                blockers++;
            }

            if (special.ActualRuntimeTicks is long actual
                && special.ExpectedRuntimeTicks is long expected
                && expected > 0
                && options.RuntimeTolerancePercent > 0)
            {
                var deltaPercent = Math.Abs(actual - expected) / (double)expected * 100d;
                if (deltaPercent > options.RuntimeTolerancePercent)
                {
                    result.HasRuntimeMismatch = true;
                    result.Issues.Add(new IntegrityIssue
                    {
                        Code = IssueCodes.RuntimeMismatch,
                        Severity = IssueSeverity.Warning,
                        IsBlocking = true,
                        ItemId = special.Id,
                        ItemTitle = special.Title,
                        Message = string.Format(
                            CultureInfo.InvariantCulture,
                            "Laufzeit {0:F1} min weicht {1:F1} % von der Soll-Laufzeit {2:F1} min ab (Toleranz {3:F1} %).",
                            TimeSpan.FromTicks(actual).TotalMinutes,
                            deltaPercent,
                            TimeSpan.FromTicks(expected).TotalMinutes,
                            options.RuntimeTolerancePercent)
                    });
                    blockers++;
                }
            }

            if (options.RequireOverview
                && string.IsNullOrWhiteSpace(special.Overview)
                && string.IsNullOrWhiteSpace(special.ExpectedOverview))
            {
                result.Issues.Add(new IntegrityIssue
                {
                    Code = IssueCodes.MetadataIncomplete,
                    Severity = IssueSeverity.Warning,
                    IsBlocking = true,
                    ItemId = special.Id,
                    ItemTitle = special.Title,
                    Message = "Metadaten unvollstaendig: kein Overview vorhanden."
                });
                blockers++;
            }

            if (options.RequirePremiereDate && special.PremiereDate is null)
            {
                result.Issues.Add(new IntegrityIssue
                {
                    Code = IssueCodes.MetadataIncomplete,
                    Severity = IssueSeverity.Warning,
                    IsBlocking = true,
                    ItemId = special.Id,
                    ItemTitle = special.Title,
                    Message = "Metadaten unvollstaendig: kein PremiereDate vorhanden."
                });
                blockers++;
            }

            if (special.AiRejectedLowConfidence)
            {
                result.HasAiUncertainty = true;
                result.Issues.Add(new IntegrityIssue
                {
                    Code = IssueCodes.AiUncertain,
                    Severity = IssueSeverity.Warning,
                    IsBlocking = true,
                    ItemId = special.Id,
                    ItemTitle = special.Title,
                    Message = string.Format(
                        CultureInfo.InvariantCulture,
                        "KI-Vorschlag verworfen: Confidence {0:F2} liegt unter dem Schwellenwert {1:F2}.",
                        special.AiConfidence,
                        options.AiConfidenceThreshold)
                });
                blockers++;
            }

            if (!special.HasPlacement)
            {
                result.Issues.Add(new IntegrityIssue
                {
                    Code = IssueCodes.UnmatchedLocal,
                    Severity = IssueSeverity.Warning,
                    IsBlocking = true,
                    ItemId = special.Id,
                    ItemTitle = special.Title,
                    Message = "Lokale Datei ohne eindeutigen Treffer: keine Position aus TVDB, TMDB oder lokaler Analyse."
                });
                blockers++;
            }

            if (blockers > 0)
            {
                result.BlockedSpecialIds.Add(special.Id);
            }
        }
    }

    private static void CheckExpectedSpecials(SeriesAnalysis analysis, IntegrityOptions options, IntegrityResult result)
    {
        foreach (var expected in analysis.ExpectedSpecials)
        {
            if (expected.MatchedSpecialId is not null)
            {
                continue;
            }

            if (options.Extras.IsExtra(expected.Title))
            {
                continue;
            }

            if (expected.IntegratedSlot is EpisodeSlot slot)
            {
                result.IntegratedSpecialCount++;
                result.Issues.Add(new IntegrityIssue
                {
                    Code = IssueCodes.IntegratedSpecial,
                    Severity = IssueSeverity.Info,
                    IsBlocking = false,
                    ItemTitle = expected.Title,
                    Message = $"\"{expected.Title}\" steckt bereits als {slot} in der regulaeren Staffel " +
                              $"({expected.IntegratedReason}). Es ist keine Aktion noetig."
                });
                continue;
            }

            var index = expected.ProviderEpisodeIndex is int idx
                ? $", S00E{idx:D2}"
                : string.Empty;

            result.Issues.Add(new IntegrityIssue
            {
                Code = IssueCodes.MissingSpecial,
                Severity = IssueSeverity.Warning,
                IsBlocking = true,
                ItemTitle = expected.Title,
                Message = $"Erwarteter Special fehlt lokal: \"{expected.Title}\" ({expected.Source}{index})."
            });
        }
    }

    /// <summary>
    /// Meldet Dateien, die keine Specials sind, sondern regulaere Folgen ohne
    /// Staffel-/Episodenzuordnung (Jellyfin legt sie deshalb unter Season 00 ab).
    /// </summary>
    private static void CheckUnassignedEpisodes(SeriesAnalysis analysis, IntegrityResult result)
    {
        if (analysis.UnassignedEpisodes.Count == 0)
        {
            return;
        }

        result.HasUnassignedEpisodes = true;

        var examples = string.Join(", ", analysis.UnassignedEpisodes
            .Take(5)
            .Select(u => $"\"{u.Title}\" ({u.DescribeGuess()})"));

        var suffix = analysis.UnassignedEpisodes.Count > 5
            ? $" und {analysis.UnassignedEpisodes.Count - 5} weitere"
            : string.Empty;

        result.Issues.Add(new IntegrityIssue
        {
            Code = IssueCodes.UnassignedEpisode,
            Severity = IssueSeverity.Warning,
            IsBlocking = false,
            Message = $"{analysis.UnassignedEpisodes.Count} Datei(en) sehen wie regulaere Folgen aus, haben aber keine " +
                      "Staffel-/Episodenzuordnung und werden deshalb nicht als Specials behandelt. " +
                      "Betroffen: " + examples + suffix + ". " +
                      "Bitte die Ordner-/Dateistruktur korrigieren (z. B. \"Serie S01E01.mkv\" in einem Staffelordner)."
        });
    }

    private static void CheckDuplicates(SeriesAnalysis analysis, IntegrityResult result)
    {
        var duplicates = analysis.Specials
            .Where(s => !s.IsIgnored && s.ProviderEpisodeIndex is not null && s.MatchedToExpected)
            .GroupBy(s => s.ProviderEpisodeIndex!.Value)
            .Where(g => g.Count() > 1)
            .ToList();

        foreach (var group in duplicates)
        {
            var titles = string.Join(", ", group.Select(s => s.Title));
            foreach (var special in group)
            {
                result.Issues.Add(new IntegrityIssue
                {
                    Code = IssueCodes.DuplicateMapping,
                    Severity = IssueSeverity.Error,
                    IsBlocking = true,
                    ItemId = special.Id,
                    ItemTitle = special.Title,
                    Message = $"Duplikat: mehrere lokale Dateien zeigen auf Provider-S00E{group.Key:D2} ({titles})."
                });
                result.BlockedSpecialIds.Add(special.Id);
            }
        }

        var sameTarget = analysis.Specials
            .Where(s => !s.IsIgnored && s.HasPlacement)
            .GroupBy(s => (
                s.ResolvedPlacement.AirsBeforeSeasonNumber,
                s.ResolvedPlacement.AirsBeforeEpisodeNumber,
                s.ResolvedPlacement.AirsAfterSeasonNumber))
            .Where(g => g.Count() > 1)
            .ToList();

        foreach (var group in sameTarget)
        {
            var titles = string.Join(", ", group.Select(s => s.Title));
            foreach (var special in group)
            {
                result.Issues.Add(new IntegrityIssue
                {
                    Code = IssueCodes.DuplicateMapping,
                    Severity = IssueSeverity.Info,
                    IsBlocking = false,
                    ItemId = special.Id,
                    ItemTitle = special.Title,
                    Message = $"Mehrere Specials teilen dieselbe Zielposition ({special.ResolvedPlacement.Describe()}). " +
                              $"Reihenfolge wird deterministisch ueber IndexNumber/SortName bestimmt: {titles}."
                });
            }
        }
    }

    private static void CheckEpisodeGaps(SeriesAnalysis analysis, IntegrityResult result)
    {
        foreach (var seasonGroup in analysis.RegularEpisodes.GroupBy(e => e.Season))
        {
            var numbers = seasonGroup.Select(e => e.Episode).OrderBy(n => n).ToList();
            if (numbers.Count == 0)
            {
                continue;
            }

            var max = numbers[^1];
            for (var i = 2; i <= max; i++)
            {
                if (!numbers.Contains(i))
                {
                    result.Issues.Add(new IntegrityIssue
                    {
                        Code = IssueCodes.EpisodeGap,
                        Severity = IssueSeverity.Info,
                        IsBlocking = false,
                        Message = $"Staffel {seasonGroup.Key:D2}: Episode {i:D2} fehlt (Luecke in der regulaeren Reihenfolge)."
                    });
                    break;
                }
            }
        }
    }

    private static SeriesStatus DeriveStatus(
        SeriesAnalysis analysis,
        IntegrityResult result,
        IntegrityOptions options)
    {
        var relevant = analysis.Specials.Where(s => !s.IsIgnored).ToList();

        var expectedOpen = analysis.ExpectedSpecials
            .Where(e => e.MatchedSpecialId is null && e.IntegratedSlot is null && !options.Extras.IsExtra(e.Title))
            .ToList();

        // Nichts zu tun: keine lokalen Specials und keine offenen Erwartungen. Erwartete
        // Specials, die bereits in einer Staffel stecken, gelten als erledigt.
        if (relevant.Count == 0 && expectedOpen.Count == 0)
        {
            return SeriesStatus.NoSpecials;
        }

        var blocking = result.Issues.Where(i => i.IsBlocking).ToList();
        var hasMissing = blocking.Any(i => i.Code == IssueCodes.MissingSpecial);
        var hasHardProblem = blocking.Any(i => i.Code is IssueCodes.UnmatchedLocal
            or IssueCodes.DuplicateMapping
            or IssueCodes.UnreadableFile
            or IssueCodes.FileTooSmall
            or IssueCodes.NoVideoStream
            or IssueCodes.MetadataIncomplete);
        var hasUnknownPosition = relevant.Any(s => !s.HasPlacement);

        if (result.HasAiUncertainty)
        {
            return SeriesStatus.ConflictAiUncertain;
        }

        if (options.Policy == PlacementPolicy.VerifiedOnly)
        {
            if (result.HasRuntimeMismatch)
            {
                return SeriesStatus.WarningRuntimeMismatch;
            }

            var applicable = relevant.Any(s => s.HasPlacement && !result.BlockedSpecialIds.Contains(s.Id));
            if (!applicable)
            {
                return SeriesStatus.HoldIncomplete;
            }

            return result.EligibleForApply ? SeriesStatus.CompleteSorted : SeriesStatus.CompleteDryRunReady;
        }

        if (hasMissing || hasHardProblem || hasUnknownPosition)
        {
            return SeriesStatus.HoldIncomplete;
        }

        if (result.HasRuntimeMismatch)
        {
            return SeriesStatus.WarningRuntimeMismatch;
        }

        return SeriesStatus.CompleteDryRunReady;
    }
}
