using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Xunit;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Tests;

public class PlaybackOrderAndCsvTests
{
    private static PlannedSpecial Planned(string id, string title, int index, ResolvedPlacement placement, PlacementOrigin origin)
    {
        return new PlannedSpecial
        {
            Id = id,
            Title = title,
            IndexNumber = index,
            Placement = placement,
            Origin = origin,
            Previous = new ExistingValues()
        };
    }

    [Fact]
    public void BuildTokens_InsertsSpecialsBeforeTheTargetEpisode()
    {
        var episodes = new List<EpisodeSlot> { new(1, 1), new(1, 2), new(1, 3) };
        var specials = new List<PlannedSpecial>
        {
            Planned("s1", "OVA", 1, PlacementCalculator.Before(1, 2), PlacementOrigin.Tvdb)
        };

        var tokens = PlaybackOrderFormatter.BuildTokens(episodes, specials);

        Assert.Equal(new[] { "S01E01", "[S00E01|TVDB]", "S01E02", "S01E03" }, tokens.ToArray());
    }

    [Fact]
    public void BuildTokens_AppendsAirsAfterSeasonSpecialsAtSeasonEnd()
    {
        var episodes = new List<EpisodeSlot> { new(1, 1), new(1, 2) };
        var specials = new List<PlannedSpecial>
        {
            Planned("s1", "Movie", 1, PlacementCalculator.AfterSeason(1), PlacementOrigin.Tmdb)
        };

        var tokens = PlaybackOrderFormatter.BuildTokens(episodes, specials);

        Assert.Equal(new[] { "S01E01", "S01E02", "[S00E01|TMDB]" }, tokens.ToArray());
    }

    [Fact]
    public void BuildTokens_EmitsEachSpecialExactlyOnce()
    {
        var episodes = new List<EpisodeSlot> { new(1, 1), new(1, 2) };
        var specials = new List<PlannedSpecial>
        {
            Planned("s1", "OVA", 1, PlacementCalculator.Before(1, 1), PlacementOrigin.Tvdb),
            Planned("s2", "OVA 2", 2, PlacementCalculator.Before(1, 2), PlacementOrigin.Tvdb)
        };

        var tokens = PlaybackOrderFormatter.BuildTokens(episodes, specials);

        Assert.Equal(2, tokens.Count(t => t.StartsWith("[", System.StringComparison.Ordinal)));
        Assert.Equal("S01E01", tokens[1]);
    }

    [Fact]
    public void Format_TruncatesLongChains()
    {
        var episodes = Enumerable.Range(1, 60).Select(n => new EpisodeSlot(1, n)).ToList();

        var text = PlaybackOrderFormatter.Format(episodes, new List<PlannedSpecial>(), maxTokens: 10);

        Assert.Contains("\u2026", text, System.StringComparison.Ordinal);
        Assert.Equal(10, text.Split(" \u2192 ").Length);
    }

    [Fact]
    public void Format_ReturnsEmptyStringWithoutEpisodes()
    {
        var text = PlaybackOrderFormatter.Format(new List<EpisodeSlot>(), new List<PlannedSpecial>());

        Assert.Equal(string.Empty, text);
    }

    [Fact]
    public void Csv_ContainsBomHeaderAndRows()
    {
        var report = new ScanReport
        {
            Series = new List<SeriesReport>
            {
                new()
                {
                    SeriesId = "s1",
                    SeriesName = "Testserie",
                    LibraryName = "Serien",
                    StatusLabel = "Vollstaendig (Dry-Run bereit)",
                    Specials = new List<SpecialReportEntry>
                    {
                        new()
                        {
                            Id = "i1",
                            Title = "OVA; mit Semikolon",
                            SeasonEpisode = "S00E01",
                            Position = "vor S01E02",
                            AirsBeforeSeasonNumber = 1,
                            AirsBeforeEpisodeNumber = 2,
                            PlannedIndexNumber = 1,
                            SourceLabel = "TVDB",
                            Confidence = 0.98d,
                            Action = "planned"
                        }
                    }
                }
            }
        };

        var csv = ReportCsvExporter.Build(report);

        Assert.StartsWith("\uFEFF", csv, System.StringComparison.Ordinal);
        Assert.Contains("Serie;Bibliothek;Status", csv, System.StringComparison.Ordinal);
        Assert.Contains("\"OVA; mit Semikolon\"", csv, System.StringComparison.Ordinal);
        Assert.Contains("vor S01E02", csv, System.StringComparison.Ordinal);
    }

    [Fact]
    public void Csv_EmitsRowForSeriesWithoutSpecials()
    {
        var report = new ScanReport
        {
            Series = new List<SeriesReport>
            {
                new() { SeriesId = "s1", SeriesName = "Ohne Specials", StatusLabel = "Keine Specials" }
            }
        };

        var csv = ReportCsvExporter.Build(report);

        Assert.Contains("Ohne Specials", csv, System.StringComparison.Ordinal);
    }
}
