using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.SpecialsOrderGuard.Configuration;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Services;

/// <summary>
/// Phase 3 (Schreibteil): setzt die geplanten Airs-Werte ueber die nativen
/// Jellyfin-Interfaces, erstellt vorher einen Snapshot und sperrt optional Felder.
/// </summary>
public sealed class SpecialsOrderGuardApplier
{
    private readonly ILibraryManager _libraryManager;
    private readonly IServerConfigurationManager _configurationManager;
    private readonly SnapshotService _snapshotService;
    private readonly NfoWriter _nfoWriter;
    private readonly ILogger<SpecialsOrderGuardApplier> _logger;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="SpecialsOrderGuardApplier"/>-Klasse.
    /// </summary>
    /// <param name="libraryManager">Der Library-Manager.</param>
    /// <param name="configurationManager">Der Server-Konfigurationsmanager.</param>
    /// <param name="snapshotService">Der Snapshot-Dienst.</param>
    /// <param name="nfoWriter">Der NFO-Schreiber.</param>
    /// <param name="logger">Der Logger.</param>
    public SpecialsOrderGuardApplier(
        ILibraryManager libraryManager,
        IServerConfigurationManager configurationManager,
        SnapshotService snapshotService,
        NfoWriter nfoWriter,
        ILogger<SpecialsOrderGuardApplier> logger)
    {
        _libraryManager = libraryManager;
        _configurationManager = configurationManager;
        _snapshotService = snapshotService;
        _nfoWriter = nfoWriter;
        _logger = logger;
    }

    /// <summary>
    /// Wendet einen Scanbericht an.
    /// </summary>
    /// <param name="report">Der Bericht mit dem Plan.</param>
    /// <param name="configuration">Die Konfiguration.</param>
    /// <param name="force">Erzwingt das Schreiben trotz aktivem DryRun.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Das Anwendungsergebnis.</returns>
    public async Task<ApplyResult> ApplyAsync(
        ScanReport report,
        PluginConfiguration configuration,
        bool force,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(configuration);

        var result = new ApplyResult { DryRun = configuration.DryRun && !force };

        if (configuration.DryRun && !force)
        {
            result.Messages.Add("DryRun ist aktiv - es wurden keine Werte geschrieben.");
            return result;
        }

        var items = new List<BaseItem>();
        var snapshotEntries = new List<SnapshotEntry>();

        foreach (var series in report.Series)
        {
            if (!series.Specials.Any(s => s.WillChange))
            {
                result.SkippedSeries++;
                continue;
            }

            var seriesApplied = false;

            foreach (var entry in series.Specials.Where(s => s.WillChange))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!Guid.TryParse(entry.Id, out var itemGuid))
                {
                    continue;
                }

                var item = _libraryManager.GetItemById(itemGuid);
                if (item is not Episode episode)
                {
                    result.Messages.Add($"Item {entry.Id} konnte nicht geladen werden.");
                    continue;
                }

                var before = new SnapshotFieldValues
                {
                    IndexNumber = episode.IndexNumber,
                    SortName = episode.SortName,
                    AirsBeforeSeasonNumber = episode.AirsBeforeSeasonNumber,
                    AirsBeforeEpisodeNumber = episode.AirsBeforeEpisodeNumber,
                    AirsAfterSeasonNumber = episode.AirsAfterSeasonNumber,
                    LockedFields = LockedFieldsAccessor.Get(episode).ToList()
                };

                episode.AirsBeforeSeasonNumber = entry.AirsBeforeSeasonNumber;
                episode.AirsBeforeEpisodeNumber = entry.AirsBeforeEpisodeNumber;
                episode.AirsAfterSeasonNumber = entry.AirsAfterSeasonNumber;

                if (entry.PlannedIndexNumber is int index)
                {
                    episode.IndexNumber = index;
                }

                if (!string.IsNullOrWhiteSpace(entry.PlannedSortName))
                {
                    episode.SortName = entry.PlannedSortName;
                }

                if (configuration.LockPlacedFields && !string.IsNullOrWhiteSpace(entry.PlannedSortName))
                {
                    var locked = before.LockedFields.ToList();
                    if (!locked.Contains("SortName", StringComparer.OrdinalIgnoreCase))
                    {
                        locked.Add("SortName");
                        LockedFieldsAccessor.Set(episode, locked);
                    }
                }

                var after = new SnapshotFieldValues
                {
                    IndexNumber = episode.IndexNumber,
                    SortName = episode.SortName,
                    AirsBeforeSeasonNumber = episode.AirsBeforeSeasonNumber,
                    AirsBeforeEpisodeNumber = episode.AirsBeforeEpisodeNumber,
                    AirsAfterSeasonNumber = episode.AirsAfterSeasonNumber,
                    LockedFields = LockedFieldsAccessor.Get(episode).ToList()
                };

                if (configuration.WriteNfoFiles)
                {
                    _nfoWriter.TryWrite(episode.Path, new ResolvedPlacement
                    {
                        AirsBeforeSeasonNumber = entry.AirsBeforeSeasonNumber,
                        AirsBeforeEpisodeNumber = entry.AirsBeforeEpisodeNumber,
                        AirsAfterSeasonNumber = entry.AirsAfterSeasonNumber
                    });
                }

                snapshotEntries.Add(new SnapshotEntry
                {
                    ItemId = entry.Id,
                    ItemName = entry.Title,
                    SeriesId = series.SeriesId,
                    SeriesName = series.SeriesName,
                    SeasonNumber = episode.ParentIndexNumber,
                    EpisodeNumber = episode.IndexNumber,
                    Before = before,
                    After = after
                });

                items.Add(episode);
                seriesApplied = true;
            }

            if (seriesApplied)
            {
                result.AppliedSeries++;
            }
            else
            {
                result.SkippedSeries++;
            }
        }

        if (items.Count == 0)
        {
            result.Messages.Add("Keine Aenderungen erforderlich - alles war bereits korrekt einsortiert.");
            return result;
        }

        if (configuration.EnsureDisplaySpecialsWithinSeasons)
        {
            EnsureDisplaySpecialsWithinSeasons();
        }

        var snapshot = _snapshotService.Create(
            "apply",
            dryRun: false,
            pluginVersion: typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "1.0.0",
            entries: snapshotEntries);

        result.SnapshotId = snapshot.SnapshotId;

        // Native Aktualisierung: Item-Metadaten werden in einem Rutsch geschrieben,
        // ohne die Items einzeln und unvollstaendig zu speichern.
        await UpdatePerSeriesAsync(items, cancellationToken).ConfigureAwait(false);

        result.UpdatedItems = items.Count;
        result.Messages.Add($"{items.Count} Item(s) in {result.AppliedSeries} Serie(n) aktualisiert.");
        result.Messages.Add($"Snapshot {snapshot.SnapshotId} mit {snapshotEntries.Count} Eintraegen erstellt.");

        _logger.LogInformation(
            "SpecialsOrderGuard: {Count} Items in {Series} Serien aktualisiert (Snapshot {Snapshot}).",
            items.Count,
            result.AppliedSeries,
            snapshot.SnapshotId);

        return result;
    }

    private void EnsureDisplaySpecialsWithinSeasons()
    {
        try
        {
            if (ServerSettingsAccessor.TryEnableDisplaySpecialsWithinSeasons(_configurationManager, _logger))
            {
                _logger.LogInformation("DisplaySpecialsWithinSeasons wurde aktiviert.");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "DisplaySpecialsWithinSeasons konnte nicht gesetzt werden.");
        }
    }

    /// <summary>
    /// Schreibt die Aenderungen serieweise.
    /// </summary>
    /// <remarks>
    /// <c>UpdateItemsAsync</c> verlangt in Jellyfin 12 einen Parent, der nicht
    /// <c>null</c> sein darf. Die Serie ist der fachlich richtige Parent ihrer Episoden.
    /// </remarks>
    private async Task UpdatePerSeriesAsync(IReadOnlyList<BaseItem> items, CancellationToken cancellationToken)
    {
        foreach (var group in items.OfType<Episode>().GroupBy(episode => episode.SeriesId.ToString()))
        {
            var groupItems = group.Cast<BaseItem>().ToList();

            await _libraryManager
                .UpdateItemsAsync(
                    groupItems,
                    ResolveSeriesParent(group.Key, groupItems),
                    ItemUpdateType.MetadataEdit,
                    cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private BaseItem ResolveSeriesParent(string seriesKey, IReadOnlyList<BaseItem> groupItems)
    {
        if (Guid.TryParse(seriesKey, out var seriesId)
            && _libraryManager.GetItemById(seriesId) is BaseItem series)
        {
            return series;
        }

        // Serie nicht mehr vorhanden: das erste Item der Gruppe verhindert einen
        // null-Parent, ohne die Aktualisierung zu verwerfen.
        return groupItems[0];
    }
}
