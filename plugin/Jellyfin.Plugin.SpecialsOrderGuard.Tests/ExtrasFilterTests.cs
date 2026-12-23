using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Xunit;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Tests;

public class ExtrasFilterTests
{
    private const string Pattern = @"\b(trailer|teaser|recap|behind[\s\-_]?the[\s\-_]?scenes|interview|promo|bloopers)\b";

    [Theory]
    [InlineData("Trailer")]
    [InlineData("Official Teaser")]
    [InlineData("Behind the Scenes")]
    [InlineData("Recap: Staffel 1")]
    [InlineData("BLOOPERS")]
    public void RecognisesExtras(string title)
    {
        var filter = new ExtrasFilter(true, Pattern);

        Assert.True(filter.IsExtra(title));
    }

    [Theory]
    [InlineData("OVA 1 - Der Anfang")]
    [InlineData("Special: Nacherzaehlung")]
    [InlineData("Bonusfolge")]
    public void DoesNotFlagRealSpecials(string title)
    {
        var filter = new ExtrasFilter(true, Pattern);

        Assert.False(filter.IsExtra(title));
    }

    [Fact]
    public void DisabledFilterNeverMatches()
    {
        var filter = ExtrasFilter.Disabled();

        Assert.False(filter.IsEnabled);
        Assert.False(filter.IsExtra("Trailer"));
    }

    [Fact]
    public void InvalidPatternDegradesGracefully()
    {
        var filter = new ExtrasFilter(true, "([unclosed");

        Assert.False(filter.IsEnabled);
        Assert.False(filter.IsExtra("Trailer"));
    }

    [Fact]
    public void NullTitleIsNeverAnExtra()
    {
        var filter = new ExtrasFilter(true, Pattern);

        Assert.False(filter.IsExtra(null));
        Assert.False(filter.IsExtra("   "));
    }
}
