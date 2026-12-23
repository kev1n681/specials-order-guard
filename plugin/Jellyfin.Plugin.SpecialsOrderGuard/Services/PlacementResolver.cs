using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SpecialsOrderGuard.Configuration;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Jellyfin.Plugin.SpecialsOrderGuard.Providers;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Services;

/// <summary>
/// Phase 1 (Aufloesung): ermittelt fuer jedes Special die Zielposition in der Reihenfolge
/// TVDB (AirsBefore/AirsAfter) -&gt; TMDB -&gt; starke lokale Analyse -&gt; KI -&gt; schwache
/// lokale Analyse (Ausstrahlungsdatum / absolute Nummer).
/// </summary>
public sealed class PlacementResolver
{
    private const string ExistingPlacementSource = "bestehende Airs-Werte";
    private const double ConfidenceTvdb = 0.98d;
    private const double ConfidenceTmdb = 0.85d;
    private const double ConfidenceLocalStrong = 0.90d;
    private const double ConfidenceLocalAirDate = 0.55d;
    private const double ConfidenceLocalAbsolute = 0.70d;

    /// <summary>Ab dieser Titelaehnlichkeit gilt ein erwarteter Special als bereits in einer Staffel enthalten.</summary>
    private const double IntegratedTitleThreshold = 0.85d;

    /// <summary>Platzhaltertitel wie "Special 1" sind fuer den Titelabgleich unbrauchbar.</summary>
    private static readonly System.Text.RegularExpressions.Regex IntegratedPlaceholderTitle = new(
        @"^(?:special|specials|extra|extras|movie|ova|oad|ona)\d*$",
        System.Text.RegularExpressions.RegexOptions.Compiled
        | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private readonly TvdbClient _tvdbClient;
    private readonly TmdbClient _tmdbClient;
    private readonly AiPlacementClient _aiClient;
    private readonly ILogger<PlacementResolver> _logger;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="PlacementResolver"/>-Klasse.
    /// </summary>
    /// <param name="tvdbClient">Der TVDB-Client.</param>
    /// <param name="tmdbClient">Der TMDB-Client.</param>
    /// <param name="aiClient">Der KI-Client.</param>
    /// <param name="logger">Der Logger.</param>
    public PlacementResolver(
        TvdbClient tvdbClient,
        TmdbClient tmdbClient,
        AiPlacementClient aiClient,
        ILogger<PlacementResolver> logger)
    {
        _tvdbClient = tvdbClient;
        _tmdbClient = tmdbClient;
        _aiClient = aiClient;
        _logger = logger;
    }

    /// <summary>
    /// Loest alle Positionen einer Serie auf.
    /// </summary>
    /// <param name="analysis">Die Serienanalyse.</param>
    /// <param name="configuration">Die Konfiguration.</param>
    /// <param name="options">Die effektiven Optionen.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Ein Task.</returns>
    public async Task ResolveAsync(
        SeriesAnalysis analysis,
        PluginConfiguration configuration,
        EffectiveSeriesOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);

        if (options.OverwriteExistingPlacements)
        {
            foreach (var special in analysis.Specials)
            {
                if (string.Equals(special.LocalSource, ExistingPlacementSource, StringComparison.Ordinal))
                {
                    special.LocalPlacement = null;
                    special.LocalSource = null;
                    special.LocalPlacementIsStrong = false;
                }
            }
        }

        await LoadProviderDataAsync(analysis, configuration, cancellationToken).ConfigureAwait(false);

        ProviderMatcher.Match(analysis);

        DetectIntegratedSpecials(analysis);

        ApplyAbsoluteNumberHints(analysis);
        ApplyAirDateHints(analysis);

        if (options.UseAiPlacement)
        {
            await ApplyAiPlacementsAsync(analysis, configuration, options, cancellationToken).ConfigureAwait(false);
        }

        foreach (var special in analysis.Specials)
        {
            ResolveSingle(special, analysis, options);
        }
    }

    /// <summary>
    /// Waehlt fuer ein Special die beste verfuegbare Quelle aus.
    /// </summary>
    /// <param name="special">Das Special.</param>
    /// <param name="analysis">Die Serienanalyse.</param>
    /// <param name="options">Die effektiven Optionen.</param>
    public static void ResolveSingle(SpecialCandidate special, SeriesAnalysis analysis, EffectiveSeriesOptions options)
    {
        ArgumentNullException.ThrowIfNull(special);
        ArgumentNullException.ThrowIfNull(analysis);

        var isTvdb = string.Equals(special.ProviderSource, "TVDB", StringComparison.OrdinalIgnoreCase);

        if (special.ProviderPlacement is { IsUsable: true })
        {
            Apply(special, special.ProviderPlacement, isTvdb ? PlacementOrigin.Tvdb : PlacementOrigin.Tmdb,
                isTvdb ? ConfidenceTvdb : ConfidenceTmdb, analysis);
            return;
        }

        if (special.LocalPlacementIsStrong && special.LocalPlacement is { IsUsable: true })
        {
            Apply(special, special.LocalPlacement, PlacementOrigin.Local, ConfidenceLocalStrong, analysis);
            return;
        }

        if (special.AiPlacement is { IsUsable: true } && special.AiConfidence >= options.AiConfidenceThreshold)
        {
            Apply(special, special.AiPlacement, PlacementOrigin.Ai, special.AiConfidence, analysis);
            return;
        }

        if (special.LocalPlacement is { IsUsable: true })
        {
            var origin = special.LocalSource?.StartsWith("Ausstrahlung", StringComparison.OrdinalIgnoreCase) == true
                ? PlacementOrigin.AirDate
                : PlacementOrigin.Local;

            var confidence = special.LocalAbsoluteEpisodeNumber is not null
                ? ConfidenceLocalAbsolute
                : ConfidenceLocalAirDate;

            Apply(special, special.LocalPlacement, origin, confidence, analysis);
            return;
        }

        special.ResolvedPlacement = new ResolvedPlacement();
        special.Origin = PlacementOrigin.None;
        special.ResolvedConfidence = 0d;
    }

    private static void Apply(
        SpecialCandidate special,
        PlacementTarget target,
        PlacementOrigin origin,
        double confidence,
        SeriesAnalysis analysis)
    {
        special.ResolvedPlacement = PlacementCalculator.Resolve(target, analysis.RegularEpisodes);
        special.Origin = special.ResolvedPlacement.IsEmpty ? PlacementOrigin.None : origin;
        special.ResolvedConfidence = special.ResolvedPlacement.IsEmpty ? 0d : confidence;
    }

    /// <summary>
    /// Erkennt erwartete Specials, die bereits als regulaere Episode in einer Staffel stecken.
    /// Diese Specials fehlen dann nur scheinbar - typisch fuer Serien, deren OVAs in die
    /// Staffeln integriert wurden.
    /// </summary>
    /// <param name="analysis">Die Serienanalyse.</param>
    public static void DetectIntegratedSpecials(SeriesAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(analysis);

        foreach (var expected in analysis.ExpectedSpecials)
        {
            expected.IntegratedSlot = null;
            expected.IntegratedReason = null;

            if (expected.MatchedSpecialId is not null || expected.IsExtra)
            {
                continue;
            }

            var normalized = ProviderMatcher.Normalize(expected.Title);

            // Zu kurze oder generische Titel ("Special 1") sind fuer den Abgleich unbrauchbar.
            if (normalized.Length < 8 || IntegratedPlaceholderTitle.IsMatch(normalized))
            {
                continue;
            }

            var bestSlot = (EpisodeSlot?)null;
            var bestScore = 0d;

            foreach (var pair in analysis.RegularEpisodeTitles)
            {
                if (string.IsNullOrWhiteSpace(pair.Value))
                {
                    continue;
                }

                var score = ProviderMatcher.Similarity(expected.Title, pair.Value);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestSlot = pair.Key;
                }
            }

            if (bestSlot is EpisodeSlot slot && bestScore >= IntegratedTitleThreshold)
            {
                expected.IntegratedSlot = slot;
                expected.IntegratedReason =
                    $"Titel entspricht {slot} (Aehnlichkeit {Math.Round(bestScore * 100d)} %)";
            }
        }
    }

    private async Task LoadProviderDataAsync(
        SeriesAnalysis analysis,
        PluginConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (configuration.UseTvdb && !string.IsNullOrWhiteSpace(configuration.TvdbApiKey))
        {
            var tvdbId = analysis.TvdbId;

            if (string.IsNullOrWhiteSpace(tvdbId))
            {
                tvdbId = await _tvdbClient
                    .FindSeriesIdAsync(analysis.SeriesName, analysis.ProductionYear, configuration, cancellationToken)
                    .ConfigureAwait(false);

                if (!string.IsNullOrWhiteSpace(tvdbId))
                {
                    analysis.TvdbId = tvdbId;
                    analysis.Notes.Add($"TVDB-ID automatisch ermittelt: {tvdbId}.");
                }
            }

            if (!string.IsNullOrWhiteSpace(tvdbId))
            {
                var data = await _tvdbClient
                    .GetSeriesDataAsync(tvdbId!, configuration, cancellationToken)
                    .ConfigureAwait(false);

                if (data is not null)
                {
                    analysis.ProviderDataAvailable = true;
                    BuildExpectedFromTvdb(analysis, data, configuration);
                    return;
                }

                analysis.ProviderFailed = true;
                analysis.Notes.Add("TVDB lieferte keine Daten - Fallback auf TMDB/lokale Analyse.");
            }
        }

        if (configuration.UseTmdb && !string.IsNullOrWhiteSpace(configuration.TmdbApiKey))
        {
            var tmdbId = analysis.TmdbId;

            if (string.IsNullOrWhiteSpace(tmdbId))
            {
                tmdbId = await _tmdbClient
                    .FindSeriesIdAsync(analysis.SeriesName, analysis.ProductionYear, configuration, cancellationToken)
                    .ConfigureAwait(false);

                if (!string.IsNullOrWhiteSpace(tmdbId))
                {
                    analysis.TmdbId = tmdbId;
                    analysis.Notes.Add($"TMDB-ID automatisch ermittelt: {tmdbId}.");
                }
            }

            if (!string.IsNullOrWhiteSpace(tmdbId))
            {
                var data = await _tmdbClient
                    .GetSeriesDataAsync(tmdbId!, configuration, cancellationToken)
                    .ConfigureAwait(false);

                if (data is not null)
                {
                    analysis.ProviderDataAvailable = true;
                    BuildExpectedFromTmdb(analysis, data, configuration);
                    return;
                }

                analysis.ProviderFailed = true;
                analysis.Notes.Add("TMDB lieferte keine Daten - Fallback auf lokale Analyse.");
            }
        }

        if (!configuration.UseTvdb && !configuration.UseTmdb)
        {
            analysis.Notes.Add("Kein Provider aktiv - es wird ausschliesslich lokal analysiert.");
        }
    }

    private static void BuildExpectedFromTvdb(
        SeriesAnalysis analysis,
        ProviderSeriesData data,
        PluginConfiguration configuration)
    {
        var extras = new ExtrasFilter(configuration.IgnoreExtras, configuration.ExtrasIgnoreRegex);
        var index = 0;

        foreach (var special in data.Specials.OrderBy(s => s.EpisodeNumber ?? int.MaxValue))
        {
            index++;

            analysis.ExpectedSpecials.Add(new ExpectedSpecial
            {
                ProviderEpisodeId = special.ProviderEpisodeId,
                ProviderEpisodeIndex = special.EpisodeNumber ?? index,
                Title = special.Name ?? $"Special {index}",
                Overview = special.Overview,
                Aired = special.Aired,
                RuntimeMinutes = special.RuntimeMinutes,
                Placement = special.AirsBefore ?? special.AirsAfter,
                Source = "TVDB",
                IsExtra = extras.IsExtra(special.Name)
            });
        }

        foreach (var special in analysis.Specials)
        {
            if (special.ProviderIds.TryGetValue("Tvdb", out var tvdbId))
            {
                var expected = analysis.ExpectedSpecials.FirstOrDefault(e =>
                    string.Equals(e.ProviderEpisodeId, tvdbId, StringComparison.OrdinalIgnoreCase));

                if (expected is not null)
                {
                    expected.MatchedSpecialId = special.Id;
                    special.MatchedToExpected = true;
                    special.ProviderEpisodeIndex = expected.ProviderEpisodeIndex;
                    special.ProviderPlacement = expected.Placement;
                    special.ProviderSource = "TVDB";

                    if (expected.RuntimeMinutes is int minutes && minutes > 0)
                    {
                        special.ExpectedRuntimeTicks = TimeSpan.FromMinutes(minutes).Ticks;
                    }

                    special.ExpectedOverview = expected.Overview;
                }
            }
        }
    }

    private static void BuildExpectedFromTmdb(
        SeriesAnalysis analysis,
        ProviderSeriesData data,
        PluginConfiguration configuration)
    {
        var extras = new ExtrasFilter(configuration.IgnoreExtras, configuration.ExtrasIgnoreRegex);
        var index = 0;

        foreach (var special in data.Specials.OrderBy(s => s.EpisodeNumber ?? int.MaxValue))
        {
            index++;

            analysis.ExpectedSpecials.Add(new ExpectedSpecial
            {
                ProviderEpisodeId = special.ProviderEpisodeId,
                ProviderEpisodeIndex = special.EpisodeNumber ?? index,
                Title = special.Name ?? $"Special {index}",
                Overview = special.Overview,
                Aired = special.Aired,
                RuntimeMinutes = special.RuntimeMinutes,
                Placement = special.AirsBefore ?? special.AirsAfter,
                Source = "TMDB",
                IsExtra = extras.IsExtra(special.Name)
            });
        }

        DeriveTmdbPlacements(analysis, data);
    }

    /// <summary>
    /// Leitet die Position eines TMDB-Specials aus der absoluten Episodenreihenfolge bzw.
    /// den Ausstrahlungsdaten ab: der Special gehoert hinter die letzte regulaere Episode,
    /// die vor ihm ausgestrahlt wurde. TMDB kennt keine Airs-Before-Felder.
    /// </summary>
    /// <param name="analysis">Die Serienanalyse.</param>
    /// <param name="data">Die TMDB-Daten.</param>
    private static void DeriveTmdbPlacements(SeriesAnalysis analysis, ProviderSeriesData data)
    {
        var source = data.AbsoluteOrder.Count > 0 ? data.AbsoluteOrder : data.Episodes;

        var ordered = source
            .Where(e => e.SeasonNumber is > 0 && e.EpisodeNumber is > 0 && e.Aired is not null)
            .OrderBy(e => e.Aired)
            .ThenBy(e => e.AbsoluteNumber ?? e.EpisodeNumber ?? 0)
            .Select(e => (Season: e.SeasonNumber!.Value, Episode: e.EpisodeNumber!.Value, Aired: e.Aired!.Value.Date))
            .ToList();

        if (ordered.Count == 0)
        {
            return;
        }

        foreach (var expected in analysis.ExpectedSpecials.Where(e =>
                     string.Equals(e.Source, "TMDB", StringComparison.OrdinalIgnoreCase)
                     && e.Placement is null
                     && e.Aired is not null))
        {
            var date = expected.Aired!.Value.Date;

            (int Season, int Episode, DateTime Aired)? previous = null;
            foreach (var entry in ordered)
            {
                if (entry.Aired <= date)
                {
                    previous = entry;
                }
                else
                {
                    break;
                }
            }

            if (previous is null)
            {
                continue;
            }

            expected.Placement = PlacementTarget.AfterEpisode(previous.Value.Season, previous.Value.Episode);
        }
    }

    private static void ApplyAbsoluteNumberHints(SeriesAnalysis analysis)
    {
        var ordered = analysis.RegularEpisodes
            .OrderBy(e => e.Season)
            .ThenBy(e => e.Episode)
            .ToList();

        if (ordered.Count == 0)
        {
            return;
        }

        foreach (var special in analysis.Specials)
        {
            if (special.LocalPlacement is { IsUsable: true } || special.LocalAbsoluteEpisodeNumber is not int absolute)
            {
                continue;
            }

            if (absolute < 1 || absolute > ordered.Count)
            {
                continue;
            }

            var slot = ordered[absolute - 1];
            special.LocalPlacement = PlacementTarget.AfterEpisode(slot.Season, slot.Episode);
            special.LocalSource = $"Absolute Episode {absolute} -> nach {slot}";
            special.LocalPlacementIsStrong = false;
        }
    }

    private static void ApplyAirDateHints(SeriesAnalysis analysis)
    {
        var dated = analysis.RegularEpisodes
            .Where(e => analysis.EpisodeAirDates.TryGetValue(e, out var date) && date is not null)
            .Select(e => (Slot: e, Date: analysis.EpisodeAirDates[e]!.Value.Date))
            .OrderBy(e => e.Date)
            .ThenBy(e => e.Slot.Season)
            .ThenBy(e => e.Slot.Episode)
            .ToList();

        if (dated.Count == 0)
        {
            return;
        }

        var first = dated[0].Date;
        var last = dated[^1].Date;

        foreach (var special in analysis.Specials)
        {
            if (special.LocalPlacement is { IsUsable: true } || special.PremiereDate is not DateTime premiere)
            {
                continue;
            }

            var date = premiere.Date;
            if (date < first || date > last.AddDays(90))
            {
                continue;
            }

            (EpisodeSlot Slot, DateTime Date)? previous = null;
            foreach (var entry in dated)
            {
                if (entry.Date <= date)
                {
                    previous = entry;
                }
                else
                {
                    break;
                }
            }

            if (previous is null)
            {
                continue;
            }

            special.LocalPlacement = PlacementTarget.AfterEpisode(previous.Value.Slot.Season, previous.Value.Slot.Episode);
            special.LocalSource = $"Ausstrahlung {date:yyyy-MM-dd} nach {previous.Value.Slot}";
            special.LocalPlacementIsStrong = false;
        }
    }

    private async Task ApplyAiPlacementsAsync(
        SeriesAnalysis analysis,
        PluginConfiguration configuration,
        EffectiveSeriesOptions options,
        CancellationToken cancellationToken)
    {
        foreach (var special in analysis.Specials)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (special.IsIgnored)
            {
                continue;
            }

            if (special.ProviderPlacement is { IsUsable: true } || special.LocalPlacementIsStrong)
            {
                continue;
            }

            AiPlacementProposal? proposal;

            try
            {
                proposal = await _aiClient
                    .ProposePlacementAsync(analysis.SeriesName, special, analysis.EpisodeAirDates, configuration, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "KI-Abfrage fuer \"{Title}\" fehlgeschlagen.", special.Title);
                continue;
            }

            if (proposal?.Placement is { IsUsable: true })
            {
                special.AiPlacement = proposal.Placement;
                special.AiConfidence = proposal.Confidence;
                special.AiReasoning = proposal.Reasoning;
                special.AiRejectedLowConfidence = proposal.Confidence < options.AiConfidenceThreshold;
            }
            else if (proposal is not null)
            {
                special.AiConfidence = proposal.Confidence;
                special.AiReasoning = proposal.Reasoning;
            }
        }
    }
}
