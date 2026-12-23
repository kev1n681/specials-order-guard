using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Jellyfin.Plugin.SpecialsOrderGuard.Providers;
using Jellyfin.Plugin.SpecialsOrderGuard.Services;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Api;

/// <summary>
/// REST-Endpunkte des Plugins. Alle Endpunkte erfordern Administratorrechte.
/// </summary>
[ApiController]
[Authorize(Policy = "RequiresElevation")]
[Route("SpecialsOrderGuard")]
public class SpecialsOrderGuardController : ControllerBase
{
    private readonly ScanCoordinator _coordinator;
    private readonly RollbackService _rollbackService;
    private readonly SnapshotService _snapshotService;
    private readonly ILibraryManager _libraryManager;
    private readonly TvdbClient _tvdbClient;
    private readonly TmdbClient _tmdbClient;
    private readonly AiPlacementClient _aiClient;
    private readonly FileCacheStore _cache;
    private readonly ILogger<SpecialsOrderGuardController> _logger;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="SpecialsOrderGuardController"/>-Klasse.
    /// </summary>
    /// <param name="coordinator">Der Scan-Koordinator.</param>
    /// <param name="rollbackService">Der Rollback-Dienst.</param>
    /// <param name="snapshotService">Der Snapshot-Dienst.</param>
    /// <param name="libraryManager">Der Library-Manager.</param>
    /// <param name="tvdbClient">Der TVDB-Client.</param>
    /// <param name="tmdbClient">Der TMDB-Client.</param>
    /// <param name="aiClient">Der KI-Client.</param>
    /// <param name="cache">Der Cache.</param>
    /// <param name="logger">Der Logger.</param>
    public SpecialsOrderGuardController(
        ScanCoordinator coordinator,
        RollbackService rollbackService,
        SnapshotService snapshotService,
        ILibraryManager libraryManager,
        TvdbClient tvdbClient,
        TmdbClient tmdbClient,
        AiPlacementClient aiClient,
        FileCacheStore cache,
        ILogger<SpecialsOrderGuardController> logger)
    {
        _coordinator = coordinator;
        _rollbackService = rollbackService;
        _snapshotService = snapshotService;
        _libraryManager = libraryManager;
        _tvdbClient = tvdbClient;
        _tmdbClient = tmdbClient;
        _aiClient = aiClient;
        _cache = cache;
        _logger = logger;
    }

    /// <summary>
    /// Liefert den letzten Pruefbericht.
    /// </summary>
    /// <returns>Der Bericht oder <c>null</c>.</returns>
    [HttpGet("Report")]
    public ActionResult<ScanReport> GetReport()
    {
        var report = _coordinator.GetReport();
        return report is null ? NoContent() : Ok(report);
    }

    /// <summary>
    /// Liefert den aktuellen Scan-Status.
    /// </summary>
    /// <returns>Der Status.</returns>
    [HttpGet("Status")]
    public ActionResult<ScanStatusResponse> GetStatus()
    {
        var status = _coordinator.Status;
        var report = _coordinator.GetReport();
        var configuration = Plugin.Instance?.Configuration;

        return Ok(new ScanStatusResponse
        {
            IsRunning = status.IsRunning,
            Progress = status.Progress,
            Step = status.Step,
            StartedAt = status.StartedAt,
            FinishedAt = status.FinishedAt,
            Error = status.Error,
            Message = status.LastMessage,
            LastScanApplied = report?.Applied ?? false,
            ReportGeneratedAt = report?.GeneratedAt,
            DryRun = configuration?.DryRun ?? true
        });
    }

    /// <summary>
    /// Startet einen Scan im Hintergrund.
    /// </summary>
    /// <param name="request">Die Anfrage.</param>
    /// <returns>Das Startergebnis.</returns>
    [HttpPost("Scan")]
    public ActionResult<StartScanResponse> StartScan([FromBody] StartScanRequest request)
    {
        request ??= new StartScanRequest();

        if (request.Apply)
        {
            var configuration = Plugin.Instance?.Configuration;
            if (configuration is { DryRun: true } && !request.Force)
            {
                return Ok(new StartScanResponse
                {
                    Started = false,
                    Error = "DryRun ist aktiv. Deaktiviere DryRun in den Einstellungen oder bestaetige das " +
                            "erzwungene Anwenden."
                });
            }
        }

        var started = _coordinator.Start(request.Apply, request.Force, request.SeriesIds, out var error);
        return Ok(new StartScanResponse { Started = started, Error = error });
    }

    /// <summary>
    /// Bricht einen laufenden Scan ab.
    /// </summary>
    /// <returns>Kein Inhalt.</returns>
    [HttpPost("Scan/Cancel")]
    public ActionResult CancelScan()
    {
        _coordinator.Cancel();
        return NoContent();
    }

    /// <summary>
    /// Liefert den letzten Bericht als Datei.
    /// </summary>
    /// <param name="format">json oder csv.</param>
    /// <returns>Die Datei.</returns>
    [HttpGet("Report/Export")]
    public ActionResult ExportReport([FromQuery] string format = "json")
    {
        var report = _coordinator.GetReport();
        if (report is null)
        {
            return NotFound("Es liegt noch kein Bericht vor.");
        }

        var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

        if (string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
        {
            var csv = ReportCsvExporter.Build(report);
            return File(new UTF8Encoding(true).GetBytes(csv), "text/csv", $"specialsorderguard-{stamp}.csv");
        }

        var json = System.Text.Json.JsonSerializer.Serialize(
            report,
            new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
            });

        return File(new UTF8Encoding(false).GetBytes(json), "application/json", $"specialsorderguard-{stamp}.json");
    }

    /// <summary>
    /// Liefert die auswaehlbaren Serien-Bibliotheken.
    /// </summary>
    /// <returns>Die Bibliotheken.</returns>
    [HttpGet("Libraries")]
    public ActionResult<IReadOnlyList<LibraryOption>> GetLibraries()
    {
        var libraries = LibraryCatalog
            .GetTvLibraries(_libraryManager)
            .Select(l => new LibraryOption
            {
                Id = l.Id,
                Name = l.Name,
                Locations = l.Locations.ToList()
            })
            .ToList();

        return Ok(libraries);
    }

    /// <summary>
    /// Liefert alle Serien der ausgewaehlten Bibliotheken.
    /// </summary>
    /// <returns>Die Serien.</returns>
    [HttpGet("Series")]
    public ActionResult<IReadOnlyList<SeriesOption>> GetSeries()
    {
        var configuration = Plugin.Instance?.Configuration;
        if (configuration is null)
        {
            return Ok(Array.Empty<SeriesOption>());
        }

        var result = new List<SeriesOption>();

        foreach (var library in LibraryCatalog.GetTvLibraries(_libraryManager))
        {
            if (!LibraryCatalog.IsLibrarySelected(configuration, library.Id))
            {
                continue;
            }

            if (!Guid.TryParse(library.Id, out var libraryGuid))
            {
                continue;
            }

            var query = new MediaBrowser.Controller.Entities.InternalItemsQuery
            {
                AncestorIds = new[] { libraryGuid },
                Recursive = true,
                IncludeItemTypes = new[] { Jellyfin.Data.Enums.BaseItemKind.Series },
                IsVirtualItem = false
            };

            foreach (var item in _libraryManager.GetItemList(query))
            {
                if (item is MediaBrowser.Controller.Entities.TV.Series series)
                {
                    result.Add(new SeriesOption
                    {
                        Id = series.Id.ToString("N"),
                        Name = series.Name ?? series.Id.ToString("N"),
                        LibraryName = library.Name,
                        ProductionYear = series.ProductionYear
                    });
                }
            }
        }

        return Ok(result.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList());
    }

    /// <summary>
    /// Listet alle vorhandenen Snapshots.
    /// </summary>
    /// <returns>Die Snapshots.</returns>
    [HttpGet("Snapshots")]
    public ActionResult<IReadOnlyList<SnapshotSummary>> GetSnapshots()
    {
        var snapshots = _snapshotService.List()
            .Select(snapshot => new SnapshotSummary
            {
                SnapshotId = snapshot.SnapshotId,
                CreatedAt = snapshot.CreatedAt,
                Kind = snapshot.Kind,
                DryRun = snapshot.DryRun,
                PluginVersion = snapshot.PluginVersion,
                EntryCount = snapshot.EntryCount,
                Series = snapshot.SeriesSummary.Select(s => new SnapshotSeriesInfo
                {
                    SeriesId = s.SeriesId,
                    SeriesName = s.SeriesName,
                    EntryCount = s.EntryCount
                }).ToList()
            })
            .ToList();

        return Ok(snapshots);
    }

    /// <summary>
    /// Liefert die Detailansicht eines Snapshots.
    /// </summary>
    /// <param name="snapshotId">Die Snapshot-ID.</param>
    /// <returns>Der Snapshot.</returns>
    [HttpGet("Snapshots/{snapshotId}")]
    public ActionResult<SnapshotDetail> GetSnapshot([FromRoute] string snapshotId)
    {
        var snapshot = _snapshotService.Load(snapshotId);
        if (snapshot is null)
        {
            return NotFound($"Snapshot {snapshotId} wurde nicht gefunden.");
        }

        return Ok(new SnapshotDetail
        {
            SnapshotId = snapshot.SnapshotId,
            CreatedAt = snapshot.CreatedAt,
            Kind = snapshot.Kind,
            DryRun = snapshot.DryRun,
            PluginVersion = snapshot.PluginVersion,
            EntryCount = snapshot.Entries.Count,
            Series = GroupSeries(snapshot),
            Entries = snapshot.Entries.Select(e => new SnapshotDiffEntry
            {
                ItemId = e.ItemId,
                ItemName = e.ItemName,
                SeriesId = e.SeriesId,
                SeriesName = e.SeriesName,
                SeasonNumber = e.SeasonNumber,
                EpisodeNumber = e.EpisodeNumber,
                Before = e.Before,
                After = e.After
            }).ToList()
        });
    }

    /// <summary>
    /// Loescht einen Snapshot.
    /// </summary>
    /// <param name="snapshotId">Die Snapshot-ID.</param>
    /// <returns>Kein Inhalt.</returns>
    [HttpDelete("Snapshots/{snapshotId}")]
    public ActionResult DeleteSnapshot([FromRoute] string snapshotId)
    {
        if (!_snapshotService.Delete(snapshotId))
        {
            return NotFound($"Snapshot {snapshotId} wurde nicht gefunden.");
        }

        return NoContent();
    }

    /// <summary>
    /// Setzt einen Snapshot zurueck (komplett oder nur fuer eine Serie).
    /// </summary>
    /// <param name="snapshotId">Die Snapshot-ID.</param>
    /// <param name="seriesId">Optionale Serien-ID.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Das Rollback-Ergebnis.</returns>
    [HttpPost("Snapshots/{snapshotId}/Rollback")]
    public async Task<ActionResult<RollbackResponse>> Rollback(
        [FromRoute] string snapshotId,
        [FromQuery] string? seriesId,
        CancellationToken cancellationToken)
    {
        var result = await _rollbackService
            .RollbackAsync(snapshotId, seriesId, cancellationToken)
            .ConfigureAwait(false);

        return Ok(new RollbackResponse
        {
            UpdatedItems = result.UpdatedItems,
            AppliedSeries = result.AppliedSeries,
            UndoSnapshotId = result.SnapshotId,
            Messages = result.Messages
        });
    }

    /// <summary>
    /// Testet den TVDB-Zugang.
    /// </summary>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Das Ergebnis.</returns>
    [HttpPost("Test/Tvdb")]
    public async Task<ActionResult<ConnectionTestResult>> TestTvdb(CancellationToken cancellationToken)
    {
        var configuration = Plugin.Instance?.Configuration;
        if (configuration is null)
        {
            return Ok(new ConnectionTestResult { Success = false, Message = "Konfiguration nicht verfuegbar." });
        }

        var success = await _tvdbClient.TestConnectionAsync(configuration.TvdbApiKey, cancellationToken)
            .ConfigureAwait(false);

        return Ok(new ConnectionTestResult
        {
            Success = success,
            Message = success ? "TVDB-Anmeldung erfolgreich." : "TVDB-Anmeldung fehlgeschlagen - API-Key pruefen."
        });
    }

    /// <summary>
    /// Testet den TMDB-Zugang.
    /// </summary>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Das Ergebnis.</returns>
    [HttpPost("Test/Tmdb")]
    public async Task<ActionResult<ConnectionTestResult>> TestTmdb(CancellationToken cancellationToken)
    {
        var configuration = Plugin.Instance?.Configuration;
        if (configuration is null)
        {
            return Ok(new ConnectionTestResult { Success = false, Message = "Konfiguration nicht verfuegbar." });
        }

        var success = await _tmdbClient.TestConnectionAsync(configuration, cancellationToken).ConfigureAwait(false);

        return Ok(new ConnectionTestResult
        {
            Success = success,
            Message = success ? "TMDB-Zugriff erfolgreich." : "TMDB-Zugriff fehlgeschlagen - Key/Token pruefen."
        });
    }

    /// <summary>
    /// Testet den KI-Endpoint.
    /// </summary>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Das Ergebnis.</returns>
    [HttpPost("Test/Ai")]
    public async Task<ActionResult<ConnectionTestResult>> TestAi(CancellationToken cancellationToken)
    {
        var configuration = Plugin.Instance?.Configuration;
        if (configuration is null)
        {
            return Ok(new ConnectionTestResult { Success = false, Message = "Konfiguration nicht verfuegbar." });
        }

        var success = await _aiClient.TestConnectionAsync(configuration, cancellationToken).ConfigureAwait(false);

        return Ok(new ConnectionTestResult
        {
            Success = success,
            Message = success ? "KI-Endpoint antwortet." : "KI-Endpoint antwortet nicht - URL/Modell pruefen."
        });
    }

    /// <summary>
    /// Leert den Provider-Cache.
    /// </summary>
    /// <returns>Die Anzahl entfernter Eintraege.</returns>
    [HttpPost("Cache/Clear")]
    public ActionResult<object> ClearCache()
    {
        var removed = _cache.Clear();
        _logger.LogInformation("Provider-Cache geleert: {Count} Eintraege.", removed);
        return Ok(new { removed });
    }

    private static List<SnapshotSeriesInfo> GroupSeries(SnapshotFile snapshot)
    {
        return snapshot.Entries
            .GroupBy(e => e.SeriesId, StringComparer.Ordinal)
            .Select(group => new SnapshotSeriesInfo
            {
                SeriesId = group.Key,
                SeriesName = group.Select(e => e.SeriesName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)),
                EntryCount = group.Count()
            })
            .OrderBy(s => s.SeriesName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
