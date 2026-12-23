using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Die gespeicherten Feldwerte eines Items.
/// </summary>
public sealed class SnapshotFieldValues
{
    /// <summary>Gets or sets die IndexNumber.</summary>
    public int? IndexNumber { get; set; }

    /// <summary>Gets or sets der SortName.</summary>
    public string? SortName { get; set; }

    /// <summary>Gets or sets AirsBeforeSeasonNumber.</summary>
    public int? AirsBeforeSeasonNumber { get; set; }

    /// <summary>Gets or sets AirsBeforeEpisodeNumber.</summary>
    public int? AirsBeforeEpisodeNumber { get; set; }

    /// <summary>Gets or sets AirsAfterSeasonNumber.</summary>
    public int? AirsAfterSeasonNumber { get; set; }

    /// <summary>Gets or sets die gesetzten LockedFields.</summary>
    public List<string> LockedFields { get; set; } = new();

    /// <summary>
    /// Vergleicht zwei Feldwerte.
    /// </summary>
    /// <param name="other">Der andere Wert.</param>
    /// <returns><c>true</c>, wenn alle Werte gleich sind.</returns>
    public bool Matches(SnapshotFieldValues? other)
    {
        if (other is null)
        {
            return false;
        }

        return IndexNumber == other.IndexNumber
               && string.Equals(SortName, other.SortName, StringComparison.Ordinal)
               && AirsBeforeSeasonNumber == other.AirsBeforeSeasonNumber
               && AirsBeforeEpisodeNumber == other.AirsBeforeEpisodeNumber
               && AirsAfterSeasonNumber == other.AirsAfterSeasonNumber
               && LockedFields.OrderBy(f => f, StringComparer.Ordinal)
                   .SequenceEqual(other.LockedFields.OrderBy(f => f, StringComparer.Ordinal), StringComparer.Ordinal);
    }

    /// <summary>
    /// Erzeugt eine tiefe Kopie.
    /// </summary>
    /// <returns>Die Kopie.</returns>
    public SnapshotFieldValues Clone() => new()
    {
        IndexNumber = IndexNumber,
        SortName = SortName,
        AirsBeforeSeasonNumber = AirsBeforeSeasonNumber,
        AirsBeforeEpisodeNumber = AirsBeforeEpisodeNumber,
        AirsAfterSeasonNumber = AirsAfterSeasonNumber,
        LockedFields = new List<string>(LockedFields)
    };
}

/// <summary>
/// Ein einzelner Item-Eintrag in einem Snapshot.
/// </summary>
public sealed class SnapshotEntry
{
    /// <summary>Gets or sets die Item-ID.</summary>
    public string ItemId { get; set; } = string.Empty;

    /// <summary>Gets or sets der Item-Titel.</summary>
    public string? ItemName { get; set; }

    /// <summary>Gets or sets die Serien-ID.</summary>
    public string SeriesId { get; set; } = string.Empty;

    /// <summary>Gets or sets der Serienname.</summary>
    public string? SeriesName { get; set; }

    /// <summary>Gets or sets die Staffelnummer.</summary>
    public int? SeasonNumber { get; set; }

    /// <summary>Gets or sets die Episodennummer.</summary>
    public int? EpisodeNumber { get; set; }

    /// <summary>Gets or sets die Werte vor der Aenderung.</summary>
    public SnapshotFieldValues Before { get; set; } = new();

    /// <summary>Gets or sets die Werte nach der Aenderung.</summary>
    public SnapshotFieldValues After { get; set; } = new();
}

/// <summary>
/// Kurzinfo zu einer in einem Snapshot enthaltenen Serie.
/// </summary>
public sealed class SnapshotSeriesSummary
{
    /// <summary>Gets or sets die Serien-ID.</summary>
    public string SeriesId { get; set; } = string.Empty;

    /// <summary>Gets or sets der Serienname.</summary>
    public string? SeriesName { get; set; }

    /// <summary>Gets or sets die Anzahl der Eintraege.</summary>
    public int EntryCount { get; set; }
}

/// <summary>
/// Ein Snapshot mit allen Aenderungen eines Durchlaufs.
/// </summary>
public sealed class SnapshotFile
{
    /// <summary>Gets or sets die Snapshot-ID.</summary>
    public string SnapshotId { get; set; } = string.Empty;

    /// <summary>Gets or sets der Erstellungszeitpunkt.</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Gets or sets die Art (apply, rollback).</summary>
    public string Kind { get; set; } = "apply";

    /// <summary>Gets or sets die Plugin-Version.</summary>
    public string PluginVersion { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether der Durchlauf ein DryRun war.</summary>
    public bool DryRun { get; set; }

    /// <summary>Gets or sets die Anzahl der Eintraege (auch ohne geladene Detaildaten verfuegbar).</summary>
    public int EntryCount { get; set; }

    /// <summary>Gets or sets die Kurzinfo der betroffenen Serien.</summary>
    public List<SnapshotSeriesSummary> SeriesSummary { get; set; } = new();

    /// <summary>Gets or sets die Eintraege.</summary>
    public List<SnapshotEntry> Entries { get; set; } = new();
}

/// <summary>
/// Verwaltet JSON-Snapshots inklusive Rotation und Rollback-Vorbereitung.
/// </summary>
public sealed class SnapshotService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _folder;
    private readonly Func<int> _maxSnapshots;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="SnapshotService"/>-Klasse.
    /// </summary>
    /// <param name="folder">Der Snapshot-Ordner.</param>
    /// <param name="maxSnapshots">Die maximale Anzahl vorgehaltener Snapshots.</param>
    public SnapshotService(string folder, Func<int> maxSnapshots)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(maxSnapshots);

        _folder = folder;
        _maxSnapshots = maxSnapshots;
        Directory.CreateDirectory(_folder);
    }

    /// <summary>
    /// Erzeugt einen neuen Snapshot.
    /// </summary>
    /// <param name="kind">Die Art des Snapshots.</param>
    /// <param name="dryRun">Ob es ein DryRun war.</param>
    /// <param name="pluginVersion">Die Plugin-Version.</param>
    /// <param name="entries">Die Eintraege.</param>
    /// <returns>Der erzeugte Snapshot.</returns>
    public SnapshotFile Create(string kind, bool dryRun, string pluginVersion, IReadOnlyList<SnapshotEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var snapshot = new SnapshotFile
        {
            SnapshotId = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)
                         + "-" + Guid.NewGuid().ToString("N")[..6],
            CreatedAt = DateTimeOffset.UtcNow,
            Kind = kind,
            DryRun = dryRun,
            PluginVersion = pluginVersion,
            Entries = entries.ToList(),
            EntryCount = entries.Count,
            SeriesSummary = entries
                .GroupBy(e => e.SeriesId, StringComparer.Ordinal)
                .Select(group => new SnapshotSeriesSummary
                {
                    SeriesId = group.Key,
                    SeriesName = group.Select(e => e.SeriesName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)),
                    EntryCount = group.Count()
                })
                .OrderBy(s => s.SeriesName, StringComparer.OrdinalIgnoreCase)
                .ToList()
        };

        var path = Path.Combine(_folder, snapshot.SnapshotId + ".json");
        File.WriteAllText(path, JsonSerializer.Serialize(snapshot, JsonOptions), Encoding.UTF8);

        Rotate();
        return snapshot;
    }

    /// <summary>
    /// Listet alle Snapshots, neueste zuerst.
    /// </summary>
    /// <returns>Die Snapshots ohne Eintraege.</returns>
    public IReadOnlyList<SnapshotFile> List()
    {
        if (!Directory.Exists(_folder))
        {
            return Array.Empty<SnapshotFile>();
        }

        var result = new List<SnapshotFile>();

        foreach (var file in Directory.EnumerateFiles(_folder, "*.json"))
        {
            var snapshot = LoadFile(file);
            if (snapshot is not null)
            {
                snapshot.Entries = new List<SnapshotEntry>();
                result.Add(snapshot);
            }
        }

        return result.OrderByDescending(s => s.CreatedAt).ToList();
    }

    /// <summary>
    /// Laedt einen Snapshot inklusive Eintraegen.
    /// </summary>
    /// <param name="snapshotId">Die Snapshot-ID.</param>
    /// <returns>Der Snapshot oder <c>null</c>.</returns>
    public SnapshotFile? Load(string snapshotId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotId);

        var path = GetPath(snapshotId);
        return File.Exists(path) ? LoadFile(path) : null;
    }

    /// <summary>
    /// Loescht einen Snapshot.
    /// </summary>
    /// <param name="snapshotId">Die Snapshot-ID.</param>
    /// <returns><c>true</c>, wenn der Snapshot entfernt wurde.</returns>
    public bool Delete(string snapshotId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotId);

        var path = GetPath(snapshotId);
        if (!File.Exists(path))
        {
            return false;
        }

        File.Delete(path);
        return true;
    }

    /// <summary>
    /// Entfernt ueberzaehlige Snapshots (aelteste zuerst).
    /// </summary>
    /// <returns>Die Anzahl entfernter Dateien.</returns>
    public int Rotate()
    {
        var max = _maxSnapshots();
        if (max <= 0)
        {
            return 0;
        }

        var files = List().ToList();
        var removed = 0;

        foreach (var snapshot in files.Skip(max))
        {
            if (Delete(snapshot.SnapshotId))
            {
                removed++;
            }
        }

        return removed;
    }

    /// <summary>
    /// Liefert alle Serien-IDs, die in einem Snapshot enthalten sind.
    /// </summary>
    /// <param name="snapshot">Der Snapshot.</param>
    /// <returns>Die Serien-IDs.</returns>
    public static IReadOnlyList<string> GetSeriesIds(SnapshotFile snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        return snapshot.Entries
            .Select(e => e.SeriesId)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private string GetPath(string snapshotId) => Path.Combine(_folder, snapshotId + ".json");

    private static SnapshotFile? LoadFile(string path)
    {
        try
        {
            var raw = File.ReadAllText(path, Encoding.UTF8);
            return JsonSerializer.Deserialize<SnapshotFile>(raw, JsonOptions);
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
}
