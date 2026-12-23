using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Xunit;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Tests;

public class EpisodeNamingAnalyzerTests
{
    [Theory]
    [InlineData("To.Love-Ru.Trouble.Ep.01", 1)]
    [InlineData("To.Love-Ru.Trouble.Ep.26", 26)]
    [InlineData("Motto.To.Love.Ru.Trouble.Ep.02", 2)]
    [InlineData("To.Love.Ru.Darkness.2nd.Ep.14", 14)]
    [InlineData("Serie - Ep. 12 - Der Kampf", 12)]
    public void EpisodeWord_IsRecognizedAsRegularEpisode(string name, int expectedEpisode)
    {
        var info = EpisodeNamingAnalyzer.Analyze(name, null);

        Assert.True(info.HasEpisodeWordNumber);
        Assert.Equal(expectedEpisode, info.Episode);
        Assert.Null(info.Season);
        Assert.True(info.LooksLikeRegularEpisode);
        Assert.False(info.HasSpecialMarker);
        Assert.False(EpisodeNamingAnalyzer.IsSpecialCandidate(info, seasonZero: false));
    }

    [Theory]
    [InlineData("To Love-Ru Trouble - Darkness 2nd - OVA 01 [ WSD 1024x576", "OVA")]
    [InlineData("To Love-Ru - Special 03 - Strand", "SPECIAL")]
    [InlineData("To Love-Ru - OAD 2", "OAD")]
    [InlineData("To Love-Ru: Trouble OVA 1: Rito wird zum Maedchen", "OVA")]
    public void SpecialMarker_WinsOverNumberDetection(string name, string marker)
    {
        var info = EpisodeNamingAnalyzer.Analyze(name, null);

        Assert.True(info.HasSpecialMarker);
        Assert.Equal(marker, info.SpecialMarker);
        Assert.True(EpisodeNamingAnalyzer.IsSpecialCandidate(info, seasonZero: false));
        Assert.True(EpisodeNamingAnalyzer.IsSpecialCandidate(info, seasonZero: true));
    }

    [Fact]
    public void ExplicitSeasonEpisode_IsRegularEpisode()
    {
        var info = EpisodeNamingAnalyzer.Analyze("Serie - S03E05 - Der Kampf", null);

        Assert.True(info.HasExplicitSeasonEpisode);
        Assert.Equal(3, info.Season);
        Assert.Equal(5, info.Episode);
        Assert.False(info.HasEpisodePart);
        Assert.False(EpisodeNamingAnalyzer.IsSpecialCandidate(info, seasonZero: false));
        Assert.False(EpisodeNamingAnalyzer.IsSpecialCandidate(info, seasonZero: true));
    }

    [Fact]
    public void SeasonEpisodeWithPart_RemainsPlacementHint()
    {
        var info = EpisodeNamingAnalyzer.Analyze("Serie - S01E04.5 - Special", null);

        Assert.True(info.HasEpisodePart);
        Assert.False(info.HasExplicitSeasonEpisode);
        Assert.True(EpisodeNamingAnalyzer.IsSpecialCandidate(info, seasonZero: true));
    }

    [Fact]
    public void ResolutionSuffix_IsNotAnEpisodePart()
    {
        var info = EpisodeNamingAnalyzer.Analyze("Serie - S01E04.1080p", null);

        Assert.False(info.HasEpisodePart);
        Assert.True(info.HasExplicitSeasonEpisode);
        Assert.Equal(4, info.Episode);
    }

    [Fact]
    public void NumberOnlyName_IsRegularOutsideSeasonZeroOnly()
    {
        var info = EpisodeNamingAnalyzer.Analyze("05", null);

        Assert.True(info.HasBareEpisodeNumber);
        Assert.Equal(5, info.Episode);
        Assert.False(EpisodeNamingAnalyzer.IsSpecialCandidate(info, seasonZero: false));
        Assert.True(EpisodeNamingAnalyzer.IsSpecialCandidate(info, seasonZero: true));
    }

    [Fact]
    public void PartWord_CountsAsRegularEpisodeOnlyOutsideSeasonZero()
    {
        var info = EpisodeNamingAnalyzer.Analyze("Serie - Teil 3 - Der Anfang", null);

        Assert.True(info.HasPartWordNumber);
        Assert.False(info.HasEpisodeWordNumber);
        Assert.True(info.LooksLikeRegularEpisode);
        Assert.False(EpisodeNamingAnalyzer.IsSpecialCandidate(info, seasonZero: false));
        Assert.True(EpisodeNamingAnalyzer.IsSpecialCandidate(info, seasonZero: true));
    }

    [Fact]
    public void UnknownName_IsKeptAsSpecial()
    {
        var info = EpisodeNamingAnalyzer.Analyze("To Love-Ru Rito und Mikan", null);

        Assert.False(info.LooksLikeRegularEpisode);
        Assert.False(info.HasSpecialMarker);
        Assert.True(EpisodeNamingAnalyzer.IsSpecialCandidate(info, seasonZero: false));
        Assert.True(EpisodeNamingAnalyzer.IsSpecialCandidate(info, seasonZero: true));
    }

    [Theory]
    [InlineData("/media/Serien/To Love-Ru/Season 2", 2)]
    [InlineData("C:\\Media\\Serien\\Attack on Titan\\Staffel 1", 1)]
    [InlineData("/media/Serien/To Love-Ru/Specials", null)]
    [InlineData("/media/Serien/To Love-Ru", null)]
    public void SeasonFromDirectory_IsGuessed(string directory, int? expected)
    {
        Assert.Equal(expected, EpisodeNamingAnalyzer.GuessSeasonFromDirectory(directory));
    }
}
