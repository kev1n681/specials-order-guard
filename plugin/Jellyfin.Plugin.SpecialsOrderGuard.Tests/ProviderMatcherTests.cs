using System;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Xunit;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Tests;

public class ProviderMatcherTests
{
    private static SeriesAnalysis BuildAnalysis()
    {
        var analysis = new SeriesAnalysis { SeriesId = "s1", SeriesName = "Testserie" };
        analysis.RegularEpisodes.Add(new EpisodeSlot(1, 1));
        return analysis;
    }

    [Fact]
    public void MatchesByProviderEpisodeIdFirst()
    {
        var analysis = BuildAnalysis();
        var local = new SpecialCandidate { Id = "local-1", Title = "Voellig anderer Titel" };
        local.ProviderIds["Tvdb"] = "555";
        analysis.Specials.Add(local);
        analysis.ExpectedSpecials.Add(new ExpectedSpecial
        {
            Title = "Erwarteter Special",
            ProviderEpisodeId = "555",
            ProviderEpisodeIndex = 1
        });

        ProviderMatcher.Match(analysis);

        Assert.Equal("local-1", analysis.ExpectedSpecials[0].MatchedSpecialId);
        Assert.True(local.MatchedToExpected);
        Assert.Equal(1, local.ProviderEpisodeIndex);
    }

    [Fact]
    public void MatchesByTitleSimilarity()
    {
        var analysis = BuildAnalysis();
        analysis.Specials.Add(new SpecialCandidate { Id = "local-2", Title = "Der grosse OVA - Teil 1" });
        analysis.ExpectedSpecials.Add(new ExpectedSpecial { Title = "Der grosse OVA Teil 1", ProviderEpisodeIndex = 1 });

        ProviderMatcher.Match(analysis);

        Assert.Equal("local-2", analysis.ExpectedSpecials[0].MatchedSpecialId);
    }

    [Fact]
    public void MatchesByAirDateWithinThreeDays()
    {
        var analysis = BuildAnalysis();
        analysis.Specials.Add(new SpecialCandidate
        {
            Id = "local-3",
            Title = "Unbekannter Titel",
            PremiereDate = new DateTime(2021, 6, 12, 0, 0, 0, DateTimeKind.Utc)
        });
        analysis.ExpectedSpecials.Add(new ExpectedSpecial
        {
            Title = "Etwas ganz anderes",
            ProviderEpisodeIndex = 1,
            Aired = new DateTime(2021, 6, 10, 0, 0, 0, DateTimeKind.Utc)
        });

        ProviderMatcher.Match(analysis);

        Assert.Equal("local-3", analysis.ExpectedSpecials[0].MatchedSpecialId);
    }

    [Fact]
    public void FallsBackToGreedyIndexOrder()
    {
        var analysis = BuildAnalysis();
        analysis.Specials.Add(new SpecialCandidate { Id = "local-4", Title = "AAA", ExistingIndexNumber = 1 });
        analysis.Specials.Add(new SpecialCandidate { Id = "local-5", Title = "BBB", ExistingIndexNumber = 2 });
        analysis.ExpectedSpecials.Add(new ExpectedSpecial { Title = "Erster", ProviderEpisodeIndex = 1 });
        analysis.ExpectedSpecials.Add(new ExpectedSpecial { Title = "Zweiter", ProviderEpisodeIndex = 2 });

        ProviderMatcher.Match(analysis);

        Assert.Equal("local-4", analysis.ExpectedSpecials[0].MatchedSpecialId);
        Assert.Equal("local-5", analysis.ExpectedSpecials[1].MatchedSpecialId);
    }

    [Fact]
    public void CopiesRuntimeAndOverviewFromExpectation()
    {
        var analysis = BuildAnalysis();
        var local = new SpecialCandidate { Id = "local-6", Title = "Passender Titel" };
        analysis.Specials.Add(local);
        analysis.ExpectedSpecials.Add(new ExpectedSpecial
        {
            Title = "Passender Titel",
            ProviderEpisodeIndex = 3,
            RuntimeMinutes = 24,
            Overview = "Inhalt"
        });

        ProviderMatcher.Match(analysis);

        Assert.Equal(TimeSpan.FromMinutes(24).Ticks, local.ExpectedRuntimeTicks);
        Assert.Equal("Inhalt", local.ExpectedOverview);
    }

    [Theory]
    [InlineData("Der grosse OVA", "dergrosseova", 1d)]
    [InlineData("Der grosse OVA", "Der-grosse-OVA!", 1d)]
    [InlineData("", "irgendwas", 0d)]
    public void SimilarityIsNormalised(string left, string right, double expected)
    {
        Assert.Equal(expected, ProviderMatcher.Similarity(left, right), 2);
    }

    [Fact]
    public void LevenshteinDistanceIsCorrect()
    {
        Assert.Equal(3, ProviderMatcher.Levenshtein("kitten", "sitting"));
        Assert.Equal(0, ProviderMatcher.Levenshtein("gleich", "gleich"));
        Assert.Equal(4, ProviderMatcher.Levenshtein("", "abcd"));
    }

    [Fact]
    public void ResetClearsPreviousMatches()
    {
        var analysis = BuildAnalysis();
        analysis.Specials.Add(new SpecialCandidate { Id = "local-7", Title = "Titel", MatchedToExpected = true });
        analysis.ExpectedSpecials.Add(new ExpectedSpecial { Title = "Titel", MatchedSpecialId = "local-7" });

        ProviderMatcher.Match(analysis);

        Assert.Equal("local-7", analysis.ExpectedSpecials[0].MatchedSpecialId);
    }
}
