using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.SpecialsOrderGuard.Configuration;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;
using SeriesStatus = Jellyfin.Plugin.SpecialsOrderGuard.Core.SeriesStatus;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Services;

/// <summary>
/// Phase 1: sammelt fuer jede ausgewaehlte Serie die regulaeren Episoden und die
/// lokal vorhandenen Specials (Season 00) samt Datei- und Metadatenfakten.
/// </summary>
public sealed class SeriesScanner
{
    private readonly ILibraryManager _libraryManager;
    private readonly LocalContentAnalyzer _localAnalyzer;
    private readonly ILogger<SeriesScanner> _logger;

    /// <summary>
    /// Endungen, die niemals einen Videostream enthalten. Unbekannte Endungen gelten
    /// bewusst als Video, damit die Pruefung keine falschen Fehler meldet.
    /// </summary>
    private static readonly HashSet<string> _nonVideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".nfo", ".txt", ".srt", ".sub", ".ass", ".ssa", ".vtt", ".json", ".xml", ".yml", ".yaml",
        ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".tbn", ".log", ".md5", ".sfv"
    };

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="SeriesScanner"/>-Klasse.
    /// </summary>
    /// <param name="libraryManager">Der Library-Manager.</param>
    /// <param name="localAnalyzer">Die lokale Inhaltsanalyse.</param>
    /// <param name="logger">Der Logger.</param>
    public SeriesScanner(
        ILibraryManager libraryManager,
        LocalContentAnalyzer localAnalyzer,
        ILogger<SeriesScanner> logger)
    {
        _libraryManager = libraryManager;
        _localAnalyzer = localAnalyzer;
        _logger = logger;
    }

    /// <summary>
    /// Sammelt alle Serien gemaess Konfiguration.
    /// </summary>
    /// <param name="configuration">Die Konfiguration.</param>
    /// <param name="seriesFilter">Optionale Einschraenkung auf bestimmte Serien-IDs.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Die Serienanalysen.</returns>
    public IReadOnlyList<SeriesAnalysis> Collect(
        PluginConfiguration configuration,
        IReadOnlyCollection<string>? seriesFilter,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var results = new List<SeriesAnalysis>();
        var libraries = LibraryCatalog.GetTvLibraries(_libraryManager);

        if (libraries.Count == 0)
        {
            _logger.LogWarning("Keine Serien-Bibliothek gefunden.");
            return results;
        }

        foreach (var library in libraries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!LibraryCatalog.IsLibrarySelected(configuration, library.Id))
            {
                continue;
            }

            foreach (var series in GetSeries(library.Id, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (seriesFilter is { Count: > 0 }
                    && !seriesFilter.Any(id => string.Equals(Normalize(id), series.Id.ToString("N"), StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (!LibraryCatalog.IsSeriesIncluded(configuration, series, out var reason))
                {
                    results.Add(new SeriesAnalysis
                    {
                        SeriesId = series.Id.ToString("N"),
                        SeriesName = series.Name ?? series.Id.ToString("N"),
                        SeriesPath = series.Path,
                        LibraryId = library.Id,
                        LibraryName = library.Name,
                        Status = SeriesStatus.Skipped,
                        Notes = { reason ?? "Serie ausgeschlossen." }
                    });
                    continue;
                }

                try
                {
                    results.Add(AnalyzeSeries(series, library, configuration, cancellationToken));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Serie {Series} konnte nicht gelesen werden.", series.Name);
                    results.Add(new SeriesAnalysis
                    {
                        SeriesId = series.Id.ToString("N"),
                        SeriesName = series.Name ?? series.Id.ToString("N"),
                        SeriesPath = series.Path,
                        LibraryId = library.Id,
                        LibraryName = library.Name,
                        Status = SeriesStatus.Error,
                        Notes = { ex.Message }
                    });
                }
            }
        }

        return results;
    }

    /// <summary>
    /// Liest alle Serien einer Bibliothek.
    /// </summary>
    /// <param name="libraryId">Die Bibliotheks-ID.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Die Serien.</returns>
    public IEnumerable<Series> GetSeries(string libraryId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(libraryId, out var libraryGuid))
        {
            yield break;
        }

        var query = new InternalItemsQuery
        {
            AncestorIds = new[] { libraryGuid },
            Recursive = true,
            IncludeItemTypes = new[] { BaseItemKind.Series },
            IsVirtualItem = false
        };

        var items = _libraryManager.GetItemList(query);

        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (item is Series series)
            {
                yield return series;
            }
        }
    }

    /// <summary>
    /// Baut die Analyse einer einzelnen Serie.
    /// </summary>
    /// <param name="series">Die Serie.</param>
    /// <param name="library">Die Bibliothek.</param>
    /// <param name="configuration">Die Konfiguration.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Die Serienanalyse.</returns>
    public SeriesAnalysis AnalyzeSeries(
        Series series,
        LibraryRef library,
        PluginConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(configuration);

        var analysis = new SeriesAnalysis
        {
            SeriesId = series.Id.ToString("N"),
            SeriesName = series.Name ?? series.Id.ToString("N"),
            SeriesPath = series.Path,
            LibraryId = library.Id,
            LibraryName = library.Name,
            ProductionYear = series.ProductionYear
        };

        analysis.TvdbId = GetProviderId(series, "Tvdb");
        analysis.TmdbId = GetProviderId(series, "Tmdb");
        analysis.ImdbId = GetProviderId(series, "Imdb");

        var episodes = GetEpisodes(series.Id, cancellationToken).ToList();

        foreach (var episode in episodes)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var season = episode.ParentIndexNumber ?? 0;
            var number = episode.IndexNumber ?? 0;

            if (season > 0 && number > 0)
            {
                var slot = new EpisodeSlot(season, number);
                analysis.RegularEpisodes.Add(slot);
                analysis.EpisodeAirDates[slot] = episode.PremiereDate;
                continue;
            }

            if (season == 0)
            {
                analysis.Specials.Add(CreateCandidate(episode, configuration));
            }
        }

        if (analysis.RegularEpisodes.Count == 0)
        {
            analysis.Notes.Add("Keine regulaeren Episoden gefunden - eine Positionierung ist nicht moeglich.");
        }

        return analysis;
    }

    /// <summary>
    /// Liest alle Episoden einer Serie.
    /// </summary>
    /// <param name="seriesId">Die Serien-ID.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Die Episoden.</returns>
    public IEnumerable<Episode> GetEpisodes(Guid seriesId, CancellationToken cancellationToken)
    {
        var query = new InternalItemsQuery
        {
            AncestorIds = new[] { seriesId },
            Recursive = true,
            IncludeItemTypes = new[] { BaseItemKind.Episode }
        };

        var items = _libraryManager.GetItemList(query);

        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (item is Episode episode)
            {
                yield return episode;
            }
        }
    }

    private SpecialCandidate CreateCandidate(Episode episode, PluginConfiguration configuration)
    {
        var candidate = new SpecialCandidate
        {
            Id = episode.Id.ToString("N"),
            Title = episode.Name ?? System.IO.Path.GetFileNameWithoutExtension(episode.Path ?? "Special"),
            Overview = episode.Overview,
            Path = episode.Path,
            PremiereDate = episode.PremiereDate,
            SeasonNumber = episode.ParentIndexNumber,
            EpisodeNumber = episode.IndexNumber,
            ExistingIndexNumber = episode.IndexNumber,
            ExistingSortName = episode.SortName,
            ExistingAirsBeforeSeasonNumber = episode.AirsBeforeSeasonNumber,
            ExistingAirsBeforeEpisodeNumber = episode.AirsBeforeEpisodeNumber,
            ExistingAirsAfterSeasonNumber = episode.AirsAfterSeasonNumber,
            ExistingLockedFields = LockedFieldsAccessor.Get(episode),
            ActualRuntimeTicks = episode.RunTimeTicks,
            FileSizeBytes = GetFileSize(episode.Path),
            IsVirtual = episode.IsVirtualItem,
            HasVideoStream = HasVideoStream(episode),
            IsReadable = IsReadable(episode)
        };

        foreach (var pair in episode.ProviderIds ?? new Dictionary<string, string>())
        {
            candidate.ProviderIds[pair.Key] = pair.Value;
        }

        if (candidate.ExistingAirsAfterSeasonNumber is > 0)
        {
            candidate.LocalPlacement = PlacementTarget.AfterSeason(candidate.ExistingAirsAfterSeasonNumber.Value);
            candidate.LocalSource = "bestehende Airs-Werte";
            candidate.LocalPlacementIsStrong = true;
        }
        else if (candidate.ExistingAirsBeforeSeasonNumber is > 0)
        {
            candidate.LocalPlacement = PlacementTarget.BeforeEpisode(
                candidate.ExistingAirsBeforeSeasonNumber.Value,
                candidate.ExistingAirsBeforeEpisodeNumber.GetValueOrDefault(1));
            candidate.LocalSource = "bestehende Airs-Werte";
            candidate.LocalPlacementIsStrong = true;
        }

        candidate.IsExtra = new ExtrasFilter(configuration.IgnoreExtras, configuration.ExtrasIgnoreRegex)
            .IsExtra(candidate.Title);

        var local = _localAnalyzer.Analyze(episode.Path);
        candidate.NfoFile = local.NfoFile;
        candidate.SubtitleSnippet = local.SubtitleSnippet;

        if (local.Placement is not null && candidate.LocalPlacement is null)
        {
            candidate.LocalPlacement = local.Placement;
            candidate.LocalSource = local.Source;
            candidate.LocalPlacementIsStrong = local.IsStrong;
        }

        candidate.LocalAbsoluteEpisodeNumber = local.AbsoluteEpisodeNumber;

        // Liegt eine regulaere Episodenbezeichnung vor, obwohl das Item in Season 00 liegt?
        if (candidate.SeasonNumber == 0 && episode.Path is not null)
        {
            var nameMatch = System.Text.RegularExpressions.Regex.Match(
                System.IO.Path.GetFileNameWithoutExtension(episode.Path),
                @"[Ss](?<s>[1-9]\d{0,1})[Ee](?<e>\d{1,3})\b");

            if (nameMatch.Success)
            {
                candidate.SuspiciousMisplacedRegular = true;
            }
        }

        return candidate;
    }

    private static string? GetProviderId(BaseItem item, string key)
    {
        if (item.ProviderIds is not null && item.ProviderIds.TryGetValue(key, out var value))
        {
            return value;
        }

        return null;
    }

    private static long? GetFileSize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            var info = new System.IO.FileInfo(path);
            return info.Exists ? info.Length : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (System.IO.IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool HasVideoStream(Episode episode)
    {
        var path = episode.Path;

        if (string.IsNullOrWhiteSpace(path))
        {
            // Items ohne eigenen Pfad werden nicht vorschnell als fehlerhaft markiert.
            return true;
        }

        var extension = System.IO.Path.GetExtension(path);

        if (string.IsNullOrEmpty(extension))
        {
            return true;
        }

        // BaseItem.MediaSources existiert in Jellyfin 12 nicht mehr; die Dateiendung ist
        // der verbleibende, versionsunabhaengige Hinweis auf einen Videostream.
        return !_nonVideoExtensions.Contains(extension);
    }

    private static bool IsReadable(BaseItem item)
    {
        if (item.IsVirtualItem)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(item.Path))
        {
            return false;
        }

        try
        {
            return System.IO.File.Exists(item.Path);
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (System.IO.IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string Normalize(string id) => id.Replace("-", string.Empty, StringComparison.Ordinal);
}
