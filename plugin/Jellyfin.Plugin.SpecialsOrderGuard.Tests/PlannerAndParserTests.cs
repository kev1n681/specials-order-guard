using System;
using System.Linq;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Jellyfin.Plugin.SpecialsOrderGuard.Providers;
using Jellyfin.Plugin.SpecialsOrderGuard.Util;
using Xunit;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Tests;

public class PlannerAndParserTests
{
    private static SeriesAnalysis Analysis(params SpecialCandidate[] specials)
    {
        var analysis = new SeriesAnalysis { SeriesId = "s1", SeriesName = "Testserie" };
        analysis.RegularEpisodes.Add(new EpisodeSlot(1, 1));
        analysis.RegularEpisodes.Add(new EpisodeSlot(1, 2));
        analysis.RegularEpisodes.Add(new EpisodeSlot(1, 3));
        analysis.Specials.AddRange(specials);
        return analysis;
    }

    private static SpecialCandidate Candidate(string id, string title, ResolvedPlacement placement, int? existing = null)
    {
        return new SpecialCandidate
        {
            Id = id,
            Title = title,
            ResolvedPlacement = placement,
            Origin = PlacementOrigin.Tvdb,
            ResolvedConfidence = 0.98d,
            ExistingIndexNumber = existing,
            ExistingSortName = existing is null ? null : $"{existing:D3} - {title}"
        };
    }

    [Fact]
    public void BuildPlan_AssignsConsecutiveIndexNumbersInPlaybackOrder()
    {
        var analysis = Analysis(
            Candidate("b", "Zweites", PlacementCalculator.Before(1, 3)),
            Candidate("a", "Erstes", PlacementCalculator.Before(1, 2)));

        var plan = PlacementPlanner.BuildPlan(analysis, normalizeSortNames: false);

        Assert.Equal(2, plan.Specials.Count);
        Assert.Equal("a", plan.Specials[0].Id);
        Assert.Equal(1, plan.Specials[0].IndexNumber);
        Assert.Equal("b", plan.Specials[1].Id);
        Assert.Equal(2, plan.Specials[1].IndexNumber);
    }

    [Fact]
    public void BuildPlan_DetectsRequiredChanges()
    {
        var analysis = Analysis(Candidate("a", "Erstes", PlacementCalculator.Before(1, 2), existing: 1));

        var plan = PlacementPlanner.BuildPlan(analysis, normalizeSortNames: false);

        Assert.True(plan.Specials[0].ChangesSomething);
        Assert.Equal(1, plan.ChangeCount);
        Assert.True(plan.HasChanges);
    }

    [Fact]
    public void BuildPlan_MarksUnchangedItems()
    {
        var candidate = Candidate("a", "Erstes", PlacementCalculator.Before(1, 2), existing: 1);
        var analysis = Analysis(candidate);

        // Werte bereits korrekt gesetzt.
        var fixedCandidate = new SpecialCandidate
        {
            Id = candidate.Id,
            Title = candidate.Title,
            ExistingIndexNumber = 1,
            ExistingSortName = candidate.ExistingSortName,
            ExistingAirsBeforeSeasonNumber = 1,
            ExistingAirsBeforeEpisodeNumber = 2,
            ResolvedPlacement = candidate.ResolvedPlacement,
            Origin = candidate.Origin
        };

        var fixedAnalysis = Analysis(fixedCandidate);
        var plan = PlacementPlanner.BuildPlan(fixedAnalysis, normalizeSortNames: false);

        Assert.False(plan.Specials[0].ChangesSomething);
        Assert.False(plan.HasChanges);
        Assert.NotNull(analysis);
    }

    [Fact]
    public void BuildPlan_NormalizesSortNameWhenEnabled()
    {
        var analysis = Analysis(Candidate("a", "OVA", PlacementCalculator.Before(1, 2)));

        var plan = PlacementPlanner.BuildPlan(analysis, normalizeSortNames: true);

        Assert.Equal("001 - OVA", plan.Specials[0].SortName);
    }

    [Fact]
    public void BuildPlan_ExcludesBlockedSpecials()
    {
        var analysis = Analysis(
            Candidate("a", "Erstes", PlacementCalculator.Before(1, 2)),
            Candidate("b", "Zweites", PlacementCalculator.Before(1, 3)));

        var plan = PlacementPlanner.BuildPlan(analysis, normalizeSortNames: false, blockedSpecialIds: new[] { "a" }.ToHashSet(StringComparer.Ordinal));

        Assert.Single(plan.Specials);
        Assert.Equal("b", plan.Specials[0].Id);
    }

    [Fact]
    public void BuildPlan_SkipsSpecialsWithoutPlacement()
    {
        var analysis = Analysis(
            Candidate("a", "Ohne Position", new ResolvedPlacement()),
            Candidate("b", "Mit Position", PlacementCalculator.Before(1, 2)));

        var plan = PlacementPlanner.BuildPlan(analysis, normalizeSortNames: false);

        Assert.Single(plan.Specials);
        Assert.Equal("b", plan.Specials[0].Id);
    }

    [Fact]
    public void ParseProposal_ReadsOpenAiEnvelope()
    {
        const string raw = "{\"choices\":[{\"message\":{\"content\":\"{\\\"targetType\\\":\\\"after_episode\\\",\\\"season\\\":2,\\\"episode\\\":5,\\\"confidence\\\":0.87,\\\"reasoning\\\":\\\"zwischen Folge 5 und 6\\\"}\"}}]}";

        var proposal = AiPlacementClient.ParseProposal(raw);

        Assert.NotNull(proposal);
        Assert.True(proposal!.IsUsable);
        Assert.Equal(SpecialTargetType.AfterEpisode, proposal.Placement!.Type);
        Assert.Equal(2, proposal.Placement.Season);
        Assert.Equal(5, proposal.Placement.Episode);
        Assert.Equal(0.87d, proposal.Confidence, 2);
    }

    [Fact]
    public void ParseProposal_StripsMarkdownFences()
    {
        const string raw = "```json\n{\"targetType\":\"after_season\",\"season\":4,\"episode\":null,\"confidence\":0.9,\"reasoning\":\"Finale\"}\n```";

        var proposal = AiPlacementClient.ParseProposal(raw);

        Assert.NotNull(proposal);
        Assert.Equal(SpecialTargetType.AfterSeason, proposal!.Placement!.Type);
        Assert.Equal(4, proposal.Placement.Season);
    }

    [Fact]
    public void ParseProposal_UnknownTargetYieldsNoPlacement()
    {
        var proposal = AiPlacementClient.ParseProposal("{\"targetType\":\"unknown\",\"season\":0,\"episode\":null,\"confidence\":0.2}");

        Assert.NotNull(proposal);
        Assert.False(proposal!.IsUsable);
        Assert.Equal(0.2d, proposal.Confidence, 2);
    }

    [Fact]
    public void ParseProposal_GarbageReturnsNull()
    {
        Assert.Null(AiPlacementClient.ParseProposal("kein json"));
        Assert.Null(AiPlacementClient.ParseProposal(null));
    }

    [Fact]
    public void JsonHelpers_HandleStringNumbersAndMissingFields()
    {
        using var document = System.Text.Json.JsonDocument.Parse(
            "{\"seasonNumber\":\"2\",\"episodeNumber\":null,\"aired\":\"2019-04-05\",\"name\":\"Test\"}");

        var root = document.RootElement;

        Assert.Equal(2, JsonHelpers.GetInt(root, "seasonNumber"));
        Assert.Null(JsonHelpers.GetInt(root, "episodeNumber"));
        Assert.Null(JsonHelpers.GetInt(root, "gibtEsNicht"));
        Assert.Equal("Test", JsonHelpers.GetString(root, "name"));
        Assert.Equal(new DateTime(2019, 4, 5, 0, 0, 0, DateTimeKind.Utc), JsonHelpers.GetDate(root, "aired"));
    }

    [Fact]
    public void JsonHelpers_TryParseLooseExtractsObjectFromProse()
    {
        using var document = JsonHelpers.TryParseLoose("Hier ist das Ergebnis: {\"a\":1} - Ende");

        Assert.NotNull(document);
        Assert.Equal(1, document!.RootElement.GetProperty("a").GetInt32());
    }

    [Fact]
    public void StatusTable_MapsEveryStatusToLabelAndTone()
    {
        foreach (var status in Enum.GetValues<SeriesStatus>())
        {
            Assert.False(string.IsNullOrWhiteSpace(StatusTable.Label(status)));
            Assert.False(string.IsNullOrWhiteSpace(StatusTable.Tone(status)));
        }
    }
}
