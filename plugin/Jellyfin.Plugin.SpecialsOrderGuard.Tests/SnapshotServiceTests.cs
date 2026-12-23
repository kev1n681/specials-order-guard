using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Xunit;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Tests;

public class SnapshotServiceTests : IDisposable
{
    private readonly string _folder;

    public SnapshotServiceTests()
    {
        _folder = Path.Combine(Path.GetTempPath(), "sog-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // Testaufraeumen ist best-effort.
        }

        GC.SuppressFinalize(this);
    }

    private static SnapshotEntry Entry(string itemId, string seriesId, int? before, int? after)
    {
        return new SnapshotEntry
        {
            ItemId = itemId,
            ItemName = "Special " + itemId,
            SeriesId = seriesId,
            SeriesName = "Serie " + seriesId,
            SeasonNumber = 0,
            EpisodeNumber = 1,
            Before = new SnapshotFieldValues { AirsBeforeSeasonNumber = before },
            After = new SnapshotFieldValues { AirsBeforeSeasonNumber = after }
        };
    }

    [Fact]
    public void CreateAndLoad_RoundTripsValues()
    {
        var service = new SnapshotService(_folder, () => 20);

        var snapshot = service.Create("apply", false, "1.0.0", new[] { Entry("i1", "s1", null, 1) });
        var loaded = service.Load(snapshot.SnapshotId);

        Assert.NotNull(loaded);
        Assert.Equal("apply", loaded!.Kind);
        Assert.Equal(1, loaded.EntryCount);
        Assert.Single(loaded.Entries);
        Assert.Null(loaded.Entries[0].Before.AirsBeforeSeasonNumber);
        Assert.Equal(1, loaded.Entries[0].After.AirsBeforeSeasonNumber);
    }

    [Fact]
    public void Create_BuildsSeriesSummary()
    {
        var service = new SnapshotService(_folder, () => 20);

        var snapshot = service.Create("apply", false, "1.0.0", new[]
        {
            Entry("i1", "s1", null, 1),
            Entry("i2", "s1", null, 2),
            Entry("i3", "s2", null, 3)
        });

        var loaded = service.Load(snapshot.SnapshotId)!;

        Assert.Equal(3, loaded.EntryCount);
        Assert.Equal(2, loaded.SeriesSummary.Count);
        Assert.Equal(2, loaded.SeriesSummary.Single(s => s.SeriesId == "s1").EntryCount);
    }

    [Fact]
    public void List_ReturnsNewestFirstAndHidesDetails()
    {
        var service = new SnapshotService(_folder, () => 20);

        var older = service.Create("apply", false, "1.0.0", new[] { Entry("i1", "s1", null, 1) });
        System.Threading.Thread.Sleep(1100);
        var newer = service.Create("rollback", false, "1.0.0", new[] { Entry("i2", "s1", 1, null) });

        var list = service.List();

        Assert.Equal(2, list.Count);
        Assert.Equal(newer.SnapshotId, list[0].SnapshotId);
        Assert.Equal(older.SnapshotId, list[1].SnapshotId);
        Assert.Empty(list[0].Entries);
        Assert.Equal(1, list[0].EntryCount);
    }

    [Fact]
    public void Rotate_RemovesOldestSnapshots()
    {
        var service = new SnapshotService(_folder, () => 2);

        var first = service.Create("apply", false, "1.0.0", new[] { Entry("i1", "s1", null, 1) });
        System.Threading.Thread.Sleep(1100);
        var second = service.Create("apply", false, "1.0.0", new[] { Entry("i2", "s1", null, 2) });
        System.Threading.Thread.Sleep(1100);
        var third = service.Create("apply", false, "1.0.0", new[] { Entry("i3", "s1", null, 3) });

        var list = service.List();

        Assert.Equal(2, list.Count);
        Assert.Null(service.Load(first.SnapshotId));
        Assert.NotNull(service.Load(second.SnapshotId));
        Assert.NotNull(service.Load(third.SnapshotId));
    }

    [Fact]
    public void Delete_RemovesFile()
    {
        var service = new SnapshotService(_folder, () => 20);
        var snapshot = service.Create("apply", false, "1.0.0", new[] { Entry("i1", "s1", null, 1) });

        Assert.True(service.Delete(snapshot.SnapshotId));
        Assert.Null(service.Load(snapshot.SnapshotId));
        Assert.False(service.Delete(snapshot.SnapshotId));
    }

    [Fact]
    public void Load_UnknownIdReturnsNull()
    {
        var service = new SnapshotService(_folder, () => 20);

        Assert.Null(service.Load("gibt-es-nicht"));
    }

    [Fact]
    public void FieldValues_MatchesDetectsDifferences()
    {
        var a = new SnapshotFieldValues { AirsBeforeSeasonNumber = 1, AirsBeforeEpisodeNumber = 2 };
        var b = new SnapshotFieldValues { AirsBeforeSeasonNumber = 1, AirsBeforeEpisodeNumber = 2 };
        var c = new SnapshotFieldValues { AirsAfterSeasonNumber = 3 };

        Assert.True(a.Matches(b));
        Assert.False(a.Matches(c));
        Assert.False(a.Matches(null));
    }

    [Fact]
    public void GetSeriesIds_ReturnsDistinctIds()
    {
        var snapshot = new SnapshotFile
        {
            Entries = new List<SnapshotEntry>
            {
                Entry("i1", "s1", null, 1),
                Entry("i2", "s1", null, 2),
                Entry("i3", "s2", null, 3)
            }
        };

        var ids = SnapshotService.GetSeriesIds(snapshot);

        Assert.Equal(2, ids.Count);
        Assert.Contains("s1", ids);
        Assert.Contains("s2", ids);
    }
}
