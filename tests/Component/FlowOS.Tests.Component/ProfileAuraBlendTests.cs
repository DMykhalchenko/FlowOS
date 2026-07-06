using FlowOS.Web.Profile;
using Xunit;

namespace FlowOS.Tests.Component;

// #2063 — the profile aura hue derives from the account's REAL discipline-element blend, not a single
// first-declared / hardcoded element. The dominant of the blend is the primary element.
public sealed class ProfileAuraBlendTests
{
    [Fact]
    public void Blend_GroupsElementsByShare_CaseInsensitive_Lowercased()
    {
        var blend = ProfileHeroClient.Blend(["Wood", "wood", "Fire"]);

        Assert.Equal(2, blend.Count);
        Assert.Equal(2.0 / 3, blend["wood"], 3);   // lowercased CSS variant key
        Assert.Equal(1.0 / 3, blend["fire"], 3);
    }

    [Fact]
    public void Blend_IgnoresUnresolvedElements_EmptyWhenNone()
    {
        Assert.Empty(ProfileHeroClient.Blend([null, "", "   "]));
    }

    [Fact]
    public void Dominant_IsTheHighestWeight_FallbackWhenEmpty()
    {
        var blend = ProfileHeroClient.Blend(["Fire", "Fire", "Water"]);
        Assert.Equal("fire", ProfileHeroClient.Dominant(blend, "wood"));

        // No disciplines resolve → neutral fallback (not a hardcoded element).
        Assert.Equal("wood", ProfileHeroClient.Dominant(ProfileHeroClient.Blend([]), "wood"));
    }
}
