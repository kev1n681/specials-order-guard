using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Xunit;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Tests;

public class PlacementCalculatorTests
{
    private static HashSet<EpisodeSlot> Episodes(params EpisodeSlot[] slots) => new(slots);

    [Fact]
    public void AfterEpisode_UsesNextEpisodeAsAirsBefore()
    {
        var episodes = Episodes(new EpisodeSlot(1, 1), new EpisodeSlot(1, 2), new EpisodeSlot(1, 3));

        var result = PlacementCalculator.Resolve(PlacementTarget.AfterEpisode(1, 1), episodes);

        Assert.Equal(1, result.AirsBeforeSeasonNumber);
        Assert.Equal(2, result.AirsBeforeEpisodeNumber);
        Assert.Null(result.AirsAfterSeasonNumber);
    }

    [Fact]
    public void AfterEpisode_LastEpisodeOfSeason_FallsBackToAirsAfterSeason()
    {
        var episodes = Episodes(new EpisodeSlot(2, 1), new EpisodeSlot(2, 2), new EpisodeSlot(3, 1));

        var result = PlacementCalculator.Resolve(PlacementTarget.AfterEpisode(2, 2), episodes);

        Assert.Null(result.AirsBeforeSeasonNumber);
        Assert.Null(result.AirsBeforeEpisodeNumber);
        Assert.Equal(2, result.AirsAfterSeasonNumber);
    }

    [Fact]
    public void AfterEpisode_LastEpisodeOfSeries_FallsBackToAirsAfterSeason()
    {
        var episodes = Episodes(new EpisodeSlot(5, 1), new EpisodeSlot(5, 2));

        var result = PlacementCalculator.Resolve(PlacementTarget.AfterEpisode(5, 2), episodes);

        Assert.Equal(5, result.AirsAfterSeasonNumber);
    }

    [Fact]
    public void BeforeEpisode_UsesAirsBefore()
    {
        var episodes = Episodes(new EpisodeSlot(1, 1), new EpisodeSlot(1, 2));

        var result = PlacementCalculator.Resolve(PlacementTarget.BeforeEpisode(1, 2), episodes);

        Assert.Equal(1, result.AirsBeforeSeasonNumber);
        Assert.Equal(2, result.AirsBeforeEpisodeNumber);
    }

    [Fact]
    public void AfterSeason_UsesAirsAfterSeason()
    {
        var episodes = Episodes(new EpisodeSlot(3, 1));

        var result = PlacementCalculator.Resolve(PlacementTarget.AfterSeason(3), episodes);

        Assert.Equal(3, result.AirsAfterSeasonNumber);
        Assert.True(result.IsEmpty == false);
    }

    [Fact]
    public void UnknownTarget_ProducesEmptyPlacement()
    {
        var result = PlacementCalculator.Resolve(new PlacementTarget(), Episodes(new EpisodeSlot(1, 1)));

        Assert.True(result.IsEmpty);
    }

    [Fact]
    public void SeasonZeroTarget_ProducesEmptyPlacement()
    {
        var target = PlacementTarget.AfterEpisode(0, 5);

        var result = PlacementCalculator.Resolve(target, Episodes(new EpisodeSlot(1, 1)));

        Assert.True(result.IsEmpty);
    }

    [Fact]
    public void NullTarget_ProducesEmptyPlacement()
    {
        var result = PlacementCalculator.Resolve(null, Episodes());

        Assert.True(result.IsEmpty);
    }

    [Fact]
    public void OrderForPlayback_SortsByInsertionPointThenPremiereDate()
    {
        var specials = new List<SortableSpecial>
        {
            new()
            {
                Id = "c",
                Title = "C",
                Placement = PlacementCalculator.AfterSeason(2),
                PremiereDate = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            },
            new()
            {
                Id = "b",
                Title = "B",
                Placement = PlacementCalculator.Before(1, 3),
                PremiereDate = new DateTime(2019, 5, 1, 0, 0, 0, DateTimeKind.Utc)
            },
            new()
            {
                Id = "a",
                Title = "A",
                Placement = PlacementCalculator.Before(1, 3),
                PremiereDate = new DateTime(2019, 4, 1, 0, 0, 0, DateTimeKind.Utc)
            }
        };

        var ordered = PlacementCalculator.OrderForPlayback(specials);

        Assert.Equal(new[] { "a", "b", "c" }, ordered.Select(s => s.Id).ToArray());
    }

    [Fact]
    public void OrderForPlayback_IsDeterministicForIdenticalPositionsAndDates()
    {
        var specials = new List<SortableSpecial>
        {
            new() { Id = "z", Title = "Gleich", Placement = PlacementCalculator.Before(1, 1) },
            new() { Id = "a", Title = "Gleich", Placement = PlacementCalculator.Before(1, 1) }
        };

        var first = PlacementCalculator.OrderForPlayback(specials).Select(s => s.Id).ToArray();
        var second = PlacementCalculator.OrderForPlayback(specials.Reverse().ToList()).Select(s => s.Id).ToArray();

        Assert.Equal(new[] { "a", "z" }, first);
        Assert.Equal(first, second);
    }

    [Fact]
    public void AssignIndexNumbers_StartsAtOneAndIsConsecutive()
    {
        var ordered = new List<SortableSpecial>
        {
            new() { Id = "x", Placement = PlacementCalculator.Before(1, 1) },
            new() { Id = "y", Placement = PlacementCalculator.Before(1, 2) }
        };

        var indexes = PlacementCalculator.AssignIndexNumbers(ordered);

        Assert.Equal(1, indexes["x"]);
        Assert.Equal(2, indexes["y"]);
    }

    [Fact]
    public void BuildSortName_PadsIndex()
    {
        Assert.Equal("003 - OVA", PlacementCalculator.BuildSortName(3, "OVA"));
    }

    [Fact]
    public void GetOrderKey_PrefersAirsBeforeOverAirsAfter()
    {
        var key = PlacementCalculator.GetOrderKey(PlacementCalculator.Before(2, 4));

        Assert.Equal(2, key.Season);
        Assert.Equal(4, key.Episode);
        Assert.Equal(0, key.Tie);
    }

    [Fact]
    public void Describe_RendersReadableText()
    {
        Assert.Equal("vor S01E03", PlacementCalculator.Before(1, 3).Describe());
        Assert.Equal("nach Staffel 04", PlacementCalculator.AfterSeason(4).Describe());
        Assert.Equal("keine Position", new ResolvedPlacement().Describe());
    }
}
