using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Services;

/// <summary>
/// Stellt gespeicherte Snapshots wieder her - komplett oder nur fuer eine einzelne Serie.
/// </summary>
public sealed class RollbackService
{
    private readonly ILibraryManager _libraryManager;
    private readonly SnapshotService _snapshotService;
    private readonly ILogger<RollbackService> _logger;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="RollbackService"/>-Klasse.
    /// </summary>
    /// <param name="libraryManager">Der Library-Manager.</param>
    /// <param name="snapshotService">Der Snapshot-Dienst.</param>
    /// <param name="logger">Der Logger.</param>
    public RollbackService(
        ILibraryManager libraryManager,
        SnapshotService snapshotService,
        ILogger<RollbackService> logger)
    {
        _libraryManager = libraryManager;
        _snapshotService = snapshotService;
        _logger = logger;
    }

    /// <summary>
    /// Fuehrt einen Rollback durch.
    /// </summary>
    /// <param name="snapshotId">Die Snapshot-ID.</param>
    /// <param name="seriesId">Optionale Einschraenkung auf eine Serie.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Das Ergebnis.</returns>
    public async Task<ApplyResult> RollbackAsync(
        string snapshotId,
        string? seriesId,
        CancellationToken cancellationToken)
    {
        var result = new ApplyResult();

        var snapshot = _snapshotService.Load(snapshotId);
        if (snapshot is null)
        {
            result.Messages.Add($"Snapshot {snapshotId} wurde nicht gefunden.");
            return result;
        }

        var entries = snapshot.Entries
            .Where(e => string.IsNullOrWhiteSpace(seriesId)
                        || string.Equals(e.SeriesId, seriesId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (entries.Count == 0)
        {
            result.Messages.Add("Der Snapshot enthaelt keine passenden Eintraege.");
            return result;
        }

        var items = new List<BaseItem>();
        var undoEntries = new List<SnapshotEntry>();

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!Guid.TryParse(entry.ItemId, out var itemGuid))
            {
                continue;
            }

            var item = _libraryManager.GetItemById(itemGuid);
            if (item is not Episode episode)
            {
                result.Messages.Add($"Item {entry.ItemId} existiert nicht mehr und wurde uebersprungen.");
                continue;
            }

            var current = new SnapshotFieldValues
            {
                IndexNumber = episode.IndexNumber,
                SortName = episode.SortName,
                AirsBeforeSeasonNumber = episode.AirsBeforeSeasonNumber,
                AirsBeforeEpisodeNumber = episode.AirsBeforeEpisodeNumber,
                AirsAfterSeasonNumber = episode.AirsAfterSeasonNumber,
                LockedFields = LockedFieldsAccessor.Get(episode).ToList()
            };

            if (current.Matches(entry.Before))
            {
                continue;
            }

            episode.AirsBeforeSeasonNumber = entry.Before.AirsBeforeSeasonNumber;
            episode.AirsBeforeEpisodeNumber = entry.Before.AirsBeforeEpisodeNumber;
            episode.AirsAfterSeasonNumber = entry.Before.AirsAfterSeasonNumber;
            episode.IndexNumber = entry.Before.IndexNumber;
            episode.SortName = entry.Before.SortName;

            if (entry.Before.LockedFields.Count > 0 || LockedFieldsAccessor.IsAvailable)
            {
                LockedFieldsAccessor.Set(episode, entry.Before.LockedFields);
            }

            undoEntries.Add(new SnapshotEntry
            {
                ItemId = entry.ItemId,
                ItemName = entry.ItemName,
                SeriesId = entry.SeriesId,
                SeriesName = entry.SeriesName,
                SeasonNumber = entry.SeasonNumber,
                EpisodeNumber = entry.EpisodeNumber,
                Before = current,
                After = entry.Before.Clone()
            });

            items.Add(episode);
        }

        if (items.Count == 0)
        {
            result.Messages.Add("Es gab nichts zurueckzusetzen - die Werte entsprachen bereits dem Snapshot.");
            return result;
        }

        var undo = _snapshotService.Create(
            "rollback",
            dryRun: false,
            pluginVersion: typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "1.0.0",
            entries: undoEntries);

        result.SnapshotId = undo.SnapshotId;

        await UpdatePerSeriesAsync(items, cancellationToken).ConfigureAwait(false);

        result.UpdatedItems = items.Count;
        result.AppliedSeries = items
            .OfType<Episode>()
            .Select(e => e.SeriesId.ToString("N"))
            .Distinct(StringComparer.Ordinal)
            .Count();

        result.Messages.Add($"{items.Count} Item(s) auf den Stand von {snapshot.SnapshotId} zurueckgesetzt.");
        result.Messages.Add($"Undo-Snapshot {undo.SnapshotId} erstellt.");

        _logger.LogInformation(
            "SpecialsOrderGuard: Rollback auf {Snapshot} fuer {Count} Items (Undo: {Undo}).",
            snapshot.SnapshotId,
            items.Count,
            undo.SnapshotId);

        return result;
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
