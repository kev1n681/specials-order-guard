using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Xunit;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Tests;

public class IntegrityCheckerTests
{
    private static SeriesAnalysis BuildAnalysis(params SpecialCandidate[] specials)
    {
        var analysis = new SeriesAnalysis { SeriesId = "series-1", SeriesName = "Testserie" };
        analysis.RegularEpisodes.Add(new EpisodeSlot(1, 1));
        analysis.RegularEpisodes.Add(new EpisodeSlot(1, 2));
        analysis.Specials.AddRange(specials);
        return analysis;
    }

    private static SpecialCandidate Special(
        string id,
        bool hasPlacement = true,
        long? size = 800L * 1024 * 1024,
        long? actual = null,
        long? expected = null,
        bool readable = true,
        bool video = true)
    {
        return new SpecialCandidate
        {
            Id = id,
            Title = "Special " + id,
            FileSizeBytes = size,
            ActualRuntimeTicks = actual,
            ExpectedRuntimeTicks = expected,
            IsReadable = readable,
            HasVideoStream = video,
            ResolvedPlacement = hasPlacement
                ? PlacementCalculator.Before(1, 2)
                : new ResolvedPlacement(),
            Origin = hasPlacement ? PlacementOrigin.Tvdb : PlacementOrigin.None
        };
    }

    private static IntegrityOptions Options(PlacementPolicy policy = PlacementPolicy.StrictAllComplete) => new()
    {
        Policy = policy,
        MinimumFileSizeBytes = 10L * 1024 * 1024,
        RuntimeTolerancePercent = 25d,
        Extras = ExtrasFilter.Disabled(),
        AiConfidenceThreshold = 0.8d
    };

    [Fact]
    public void CompleteSeries_IsDryRunReady()
    {
        var analysis = BuildAnalysis(Special("a"));

        var result = IntegrityChecker.Evaluate(analysis, Options());

        Assert.Equal(SeriesStatus.CompleteDryRunReady, result.Status);
        Assert.True(result.EligibleForApply);
        Assert.Empty(result.Issues.Where(i => i.IsBlocking));
    }

    [Fact]
    public void MissingExpectedSpecial_HoldsSeriesInStrictMode()
    {
        var analysis = BuildAnalysis(Special("a"));
        analysis.ExpectedSpecials.Add(new ExpectedSpecial { Title = "Fehlender Special", ProviderEpisodeIndex = 2 });

        var result = IntegrityChecker.Evaluate(analysis, Options());

        Assert.Equal(SeriesStatus.HoldIncomplete, result.Status);
        Assert.False(result.EligibleForApply);
        Assert.Contains(result.Issues, i => i.Code == IssueCodes.MissingSpecial);
    }

    [Fact]
    public void MissingExpectedSpecial_IsToleratedInVerifiedOnlyMode()
    {
        var analysis = BuildAnalysis(Special("a"));
        analysis.ExpectedSpecials.Add(new ExpectedSpecial { Title = "Fehlender Special", ProviderEpisodeIndex = 2 });

        var result = IntegrityChecker.Evaluate(analysis, Options(PlacementPolicy.VerifiedOnly));

        Assert.True(result.EligibleForApply);
        Assert.Equal(SeriesStatus.CompleteDryRunReady, result.Status);
    }

    [Fact]
    public void FileTooSmall_IsReportedAndBlocks()
    {
        var analysis = BuildAnalysis(Special("a", size: 1024));

        var result = IntegrityChecker.Evaluate(analysis, Options());

        Assert.Contains(result.Issues, i => i.Code == IssueCodes.FileTooSmall);
        Assert.Equal(SeriesStatus.HoldIncomplete, result.Status);
    }

    [Fact]
    public void UnreadableFile_IsReportedAndBlocks()
    {
        var analysis = BuildAnalysis(Special("a", readable: false));

        var result = IntegrityChecker.Evaluate(analysis, Options());

        Assert.Contains(result.Issues, i => i.Code == IssueCodes.UnreadableFile);
        Assert.False(result.EligibleForApply);
    }

    [Fact]
    public void MissingVideoStream_IsReportedAndBlocks()
    {
        var analysis = BuildAnalysis(Special("a", video: false));

        var result = IntegrityChecker.Evaluate(analysis, Options());

        Assert.Contains(result.Issues, i => i.Code == IssueCodes.NoVideoStream);
    }

    [Fact]
    public void RuntimeMismatch_ProducesWarningStatus()
    {
        var actual = TimeSpan.FromMinutes(12).Ticks;
        var expected = TimeSpan.FromMinutes(24).Ticks;
        var analysis = BuildAnalysis(Special("a", actual: actual, expected: expected));

        var result = IntegrityChecker.Evaluate(analysis, Options());

        Assert.Equal(SeriesStatus.WarningRuntimeMismatch, result.Status);
        Assert.False(result.EligibleForApply);
        Assert.Contains(result.Issues, i => i.Code == IssueCodes.RuntimeMismatch);
    }

    [Fact]
    public void RuntimeWithinTolerance_IsNotReported()
    {
        var actual = TimeSpan.FromMinutes(23).Ticks;
        var expected = TimeSpan.FromMinutes(24).Ticks;
        var analysis = BuildAnalysis(Special("a", actual: actual, expected: expected));

        var result = IntegrityChecker.Evaluate(analysis, Options());

        Assert.Equal(SeriesStatus.CompleteDryRunReady, result.Status);
    }

    [Fact]
    public void UnmatchedLocalFile_BlocksInStrictMode()
    {
        var analysis = BuildAnalysis(Special("a", hasPlacement: false));

        var result = IntegrityChecker.Evaluate(analysis, Options());

        Assert.Equal(SeriesStatus.HoldIncomplete, result.Status);
        Assert.Contains(result.Issues, i => i.Code == IssueCodes.UnmatchedLocal);
    }

    [Fact]
    public void DuplicateProviderMapping_IsReportedAsError()
    {
        var first = Special("a");
        first.ProviderEpisodeIndex = 1;
        first.MatchedToExpected = true;

        var second = Special("b");
        second.ProviderEpisodeIndex = 1;
        second.MatchedToExpected = true;

        var analysis = BuildAnalysis(first, second);

        var result = IntegrityChecker.Evaluate(analysis, Options());

        Assert.Contains(result.Issues, i => i.Code == IssueCodes.DuplicateMapping && i.Severity == IssueSeverity.Error);
        Assert.Contains("a", result.BlockedSpecialIds);
        Assert.Contains("b", result.BlockedSpecialIds);
    }

    [Fact]
    public void AiBelowThreshold_ProducesConflictStatus()
    {
        var special = Special("a", hasPlacement: false);
        special.AiPlacement = PlacementTarget.AfterEpisode(1, 1);
        special.AiConfidence = 0.4d;
        special.AiRejectedLowConfidence = true;

        var analysis = BuildAnalysis(special);

        var result = IntegrityChecker.Evaluate(analysis, Options());

        Assert.Equal(SeriesStatus.ConflictAiUncertain, result.Status);
        Assert.Contains(result.Issues, i => i.Code == IssueCodes.AiUncertain);
    }

    [Fact]
    public void NoSpecialsAtAll_ProducesNoSpecialsStatus()
    {
        var analysis = BuildAnalysis();

        var result = IntegrityChecker.Evaluate(analysis, Options());

        Assert.Equal(SeriesStatus.NoSpecials, result.Status);
    }

    [Fact]
    public void EpisodeGap_IsReportedAsInformationOnly()
    {
        var analysis = BuildAnalysis(Special("a"));
        analysis.RegularEpisodes.Add(new EpisodeSlot(1, 4));

        var result = IntegrityChecker.Evaluate(analysis, Options());

        var gap = Assert.Single(result.Issues.Where(i => i.Code == IssueCodes.EpisodeGap));
        Assert.False(gap.IsBlocking);
    }

    [Fact]
    public void ExtrasAreExcludedFromMissingDetection()
    {
        var analysis = BuildAnalysis(Special("a"));
        analysis.ExpectedSpecials.Add(new ExpectedSpecial { Title = "Trailer zur Staffel 1" });

        var options = Options();
        options.Extras = new ExtrasFilter(true, "trailer|teaser");

        var result = IntegrityChecker.Evaluate(analysis, options);

        Assert.Equal(SeriesStatus.CompleteDryRunReady, result.Status);
        Assert.DoesNotContain(result.Issues, i => i.Code == IssueCodes.MissingSpecial);
    }

    [Fact]
    public void UnassignedRegularEpisodes_AreReportedWithoutBlocking()
    {
        var analysis = BuildAnalysis(Special("a"));
        analysis.UnassignedEpisodes.Add(new UnassignedEpisode
        {
            Id = "u1",
            Title = "Motto.To.Love.Ru.Trouble.Ep.01",
            Reason = "Name nennt Episode 01 ohne Staffel",
            GuessedEpisode = 1
        });

        var result = IntegrityChecker.Evaluate(analysis, Options());

        Assert.True(result.HasUnassignedEpisodes);
        Assert.Contains(result.Issues, i => i.Code == IssueCodes.UnassignedEpisode && !i.IsBlocking);
        Assert.Equal(SeriesStatus.CompleteDryRunReady, result.Status);
        Assert.True(result.EligibleForApply);
    }

    [Fact]
    public void IntegratedExpectedSpecials_ProduceNoSpecialsStatus()
    {
        var analysis = BuildAnalysis();
        analysis.ExpectedSpecials.Add(new ExpectedSpecial
        {
            Title = "Ilses Notizbuch",
            ProviderEpisodeIndex = 1,
            IntegratedSlot = new EpisodeSlot(1, 3),
            IntegratedReason = "Titel entspricht S01E03"
        });

        var result = IntegrityChecker.Evaluate(analysis, Options());

        Assert.Equal(SeriesStatus.NoSpecials, result.Status);
        Assert.Equal(1, result.IntegratedSpecialCount);
        Assert.Contains(result.Issues, i => i.Code == IssueCodes.IntegratedSpecial && !i.IsBlocking);
        Assert.DoesNotContain(result.Issues, i => i.Code == IssueCodes.MissingSpecial);
    }

    [Fact]
    public void NotIntegratedExpectedSpecial_StillHoldsSeries()
    {
        var analysis = BuildAnalysis();
        analysis.ExpectedSpecials.Add(new ExpectedSpecial
        {
            Title = "Ilses Notizbuch",
            ProviderEpisodeIndex = 1,
            IntegratedSlot = new EpisodeSlot(1, 3),
            IntegratedReason = "Titel entspricht S01E03"
        });
        analysis.ExpectedSpecials.Add(new ExpectedSpecial
        {
            Title = "Ein wirklich fehlender Special",
            ProviderEpisodeIndex = 2
        });

        var result = IntegrityChecker.Evaluate(analysis, Options());

        Assert.Equal(SeriesStatus.HoldIncomplete, result.Status);
        Assert.Contains(result.Issues, i => i.Code == IssueCodes.MissingSpecial);
    }
}
