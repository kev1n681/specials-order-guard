using System;
using System.IO;
using System.Text;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Xunit;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Tests;

public class LocalContentAnalyzerTests : IDisposable
{
    private readonly string _folder;

    public LocalContentAnalyzerTests()
    {
        _folder = Path.Combine(Path.GetTempPath(), "sog-local-" + Guid.NewGuid().ToString("N"));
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
            // best-effort
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public void FileNamePattern_AfterEpisodeIsDetected()
    {
        var result = new LocalAnalysisResult();

        LocalContentAnalyzer.AnalyzeFileName("Serie - S02E05.5 - Special", result);

        Assert.NotNull(result.Placement);
        Assert.Equal(SpecialTargetType.AfterEpisode, result.Placement!.Type);
        Assert.Equal(2, result.Placement.Season);
        Assert.Equal(5, result.Placement.Episode);
        Assert.True(result.IsStrong);
    }

    [Fact]
    public void FileNameHint_AfterEpisodeIsDetected()
    {
        var result = new LocalAnalysisResult();

        LocalContentAnalyzer.AnalyzeFileName("Special nach S01E03", result);

        Assert.NotNull(result.Placement);
        Assert.Equal(SpecialTargetType.AfterEpisode, result.Placement!.Type);
        Assert.Equal(1, result.Placement.Season);
        Assert.Equal(3, result.Placement.Episode);
    }

    [Fact]
    public void AbsoluteNumber_IsCapturedWhenNoEpisodePatternExists()
    {
        var result = new LocalAnalysisResult();

        LocalContentAnalyzer.AnalyzeFileName("012 - OVA Der Anfang", result);

        Assert.Equal(12, result.AbsoluteEpisodeNumber);
        Assert.Null(result.Placement);
    }

    [Fact]
    public void NfoTags_ProduceStrongPlacement()
    {
        var nfoPath = Path.Combine(_folder, "special.nfo");
        File.WriteAllText(
            nfoPath,
            "<episodedetails><title>Special</title><airsbefore_season>3</airsbefore_season><airsbefore_episode>7</airsbefore_episode></episodedetails>",
            Encoding.UTF8);

        var result = new LocalAnalysisResult();
        LocalContentAnalyzer.AnalyzeNfo(_folder, "special", result);

        Assert.NotNull(result.Placement);
        Assert.Equal(SpecialTargetType.BeforeEpisode, result.Placement!.Type);
        Assert.Equal(3, result.Placement.Season);
        Assert.Equal(7, result.Placement.Episode);
        Assert.True(result.IsStrong);
        Assert.Equal(nfoPath, result.NfoFile);
    }

    [Fact]
    public void NfoAirsAfterSeason_WinsOverAirsBefore()
    {
        File.WriteAllText(
            Path.Combine(_folder, "ep.nfo"),
            "<episodedetails><airsbefore_season>1</airsbefore_season><airsbefore_episode>2</airsbefore_episode><airsafter_season>4</airsafter_season></episodedetails>",
            Encoding.UTF8);

        var result = new LocalAnalysisResult();
        LocalContentAnalyzer.AnalyzeNfo(_folder, "ep", result);

        Assert.Equal(SpecialTargetType.AfterSeason, result.Placement!.Type);
        Assert.Equal(4, result.Placement.Season);
    }

    [Fact]
    public void BrokenNfoDoesNotThrow()
    {
        File.WriteAllText(Path.Combine(_folder, "broken.nfo"), "<episodedetails><title>unclosed", Encoding.UTF8);

        var result = new LocalAnalysisResult();
        LocalContentAnalyzer.AnalyzeNfo(_folder, "broken", result);

        Assert.Null(result.Placement);
    }

    [Fact]
    public void SubtitleSnippet_SkipsTimingLines()
    {
        File.WriteAllText(
            Path.Combine(_folder, "special.srt"),
            "1\n00:00:01,000 --> 00:00:03,000\nDer Anfang der Folge.\n\n2\n00:00:04,000 --> 00:00:06,000\nDas Ende der Folge.\n",
            Encoding.UTF8);

        var snippet = LocalContentAnalyzer.ReadSubtitleSnippet(_folder, "special");

        Assert.NotNull(snippet);
        Assert.Contains("Der Anfang der Folge.", snippet!, StringComparison.Ordinal);
        Assert.DoesNotContain("-->", snippet!, StringComparison.Ordinal);
    }

    [Fact]
    public void Analyze_OnMissingPathReturnsEmptyResult()
    {
        var analyzer = new LocalContentAnalyzer();

        var result = analyzer.Analyze(Path.Combine(_folder, "nicht-vorhanden.mkv"));

        Assert.Null(result.Placement);
        Assert.Null(result.SubtitleSnippet);
    }

    [Fact]
    public void Analyze_ReadsNfoAndSubtitleForExistingMediaFile()
    {
        var mediaPath = Path.Combine(_folder, "Serie - S01E04.2 - OVA.mkv");
        File.WriteAllText(mediaPath, "dummy", Encoding.UTF8);
        File.WriteAllText(
            Path.Combine(_folder, "Serie - S01E04.2 - OVA.srt"),
            "1\n00:00:01,000 --> 00:00:02,000\nTestinhalt\n",
            Encoding.UTF8);

        var analyzer = new LocalContentAnalyzer();
        var result = analyzer.Analyze(mediaPath);

        Assert.NotNull(result.Placement);
        Assert.Equal(SpecialTargetType.AfterEpisode, result.Placement!.Type);
        Assert.NotNull(result.SubtitleSnippet);
    }
}
