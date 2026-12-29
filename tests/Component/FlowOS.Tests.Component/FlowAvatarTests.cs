using System.Text.RegularExpressions;
using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Shared.Nebula;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #1988 — the discipline-light nebula's filament paths reached out to r≈51 in the 100x100 viewBox,
// whose flat edges sit at exactly r=50. The SVG's own viewBox hard-clips anything past that boundary,
// so paths reaching/exceeding r=50 in the cardinal directions got clipped flush at the edges while the
// (untouched) diagonal/corner directions stayed soft — a visible rounded-square halo around the avatar
// instead of an organic circular fade. Filaments must stay well inside r=50 so the blur (stdDeviation
// 3.3, ~3σ≈10 spread) fully fades before reaching the viewBox boundary in every direction.
public sealed class FlowAvatarTests : FlowOSTestContext
{
    private const double Cx = 50, Cy = 50;
    private const double SafeMaxRadius = 45; // r=38 path bound + ~half the max stroke width, well under 50

    [Fact]
    public void NebulaFilaments_StayWellInsideTheViewBox_NoHardEdgeClip()
    {
        var cut = Render<FlowAvatar>(p => p
            .Add(c => c.FirstLetter, "D")
            .Add(c => c.Disciplines, new Dictionary<string, double> { ["wood"] = 1.0, ["fire"] = 0.6 })
            .Add(c => c.Practice, 80)
            .Add(c => c.Size, 96));

        var paths = cut.FindAll("path");
        Assert.NotEmpty(paths);

        foreach (var path in paths)
        {
            var d = path.GetAttribute("d") ?? "";
            foreach (Match m in Regex.Matches(d, @"(-?\d+(?:\.\d+)?)\s+(-?\d+(?:\.\d+)?)"))
            {
                var x = double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                var y = double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
                var radius = Math.Sqrt(Math.Pow(x - Cx, 2) + Math.Pow(y - Cy, 2));
                Assert.True(radius <= SafeMaxRadius,
                    $"Filament point ({x}, {y}) is at radius {radius:F1} from centre — exceeds the safe {SafeMaxRadius} bound and would clip against the viewBox edge (#1988).");
            }
        }
    }

    // #4006 — Build() computed filament/haze counts purely from Practice, with zero reference to Size,
    // so a 32px list-row avatar paid the same render cost as a 140px hero. Below IconSizeThreshold the
    // nebula must degrade to the dominant discipline colour only, with fewer filaments and no haze.
    [Fact]
    public void IconSize_DegradesToDominantColourOnly_FewerFilaments_NoHaze()
    {
        var disciplines = new Dictionary<string, double> { ["wood"] = 1.0, ["fire"] = 0.6, ["water"] = 0.3 };

        var icon = Render<FlowAvatar>(p => p
            .Add(c => c.FirstLetter, "D")
            .Add(c => c.Disciplines, disciplines)
            .Add(c => c.Practice, 80)
            .Add(c => c.Size, 32));

        var large = Render<FlowAvatar>(p => p
            .Add(c => c.FirstLetter, "D")
            .Add(c => c.Disciplines, disciplines)
            .Add(c => c.Practice, 80)
            .Add(c => c.Size, 96));

        var iconPaths = icon.FindAll("path");
        var largePaths = large.FindAll("path");
        Assert.NotEmpty(iconPaths);
        Assert.True(iconPaths.Count < largePaths.Count,
            $"icon-size ({iconPaths.Count} filaments) should render fewer filaments than large ({largePaths.Count}).");

        var iconColours = iconPaths.Select(p => p.GetAttribute("stroke")).Distinct();
        Assert.Single(iconColours);

        var iconHaze = icon.FindAll("g[filter*='nbf'] circle");
        Assert.Empty(iconHaze);
    }

    // Ambient (profile-hero full-bleed) is never icon-sized — the degradation must not apply there
    // even when a caller passes a small Size, since Ambient ignores Size for layout entirely.
    [Fact]
    public void Ambient_IsExemptFromIconSizeDegradation()
    {
        var cut = Render<FlowAvatar>(p => p
            .Add(c => c.FirstLetter, "D")
            .Add(c => c.Disciplines, new Dictionary<string, double> { ["wood"] = 1.0, ["fire"] = 0.6 })
            .Add(c => c.Practice, 80)
            .Add(c => c.Ambient, true)
            .Add(c => c.Size, 32));

        var haze = cut.FindAll("g[filter*='nbf'] circle");
        Assert.NotEmpty(haze);
    }

    // #5481 — canon §7 core:nebula ratio: the core (photo/initial) fills nearly the whole circle at
    // everyday sizes, the nebula recedes to a thin edge halo. CorePortion is now resolved by the
    // component itself from Size, not hardcoded per call site — these assert the resolution, not a
    // literal caller-supplied value.
    private static double OuterCoreRadius(IRenderedComponent<FlowAvatar> cut)
        => double.Parse(cut.Find("circle[fill^='url(#nbc']").GetAttribute("r")!,
            System.Globalization.CultureInfo.InvariantCulture);

    private static void AssertClose(double expected, double actual, double tolerance = 0.05)
        => Assert.True(Math.Abs(expected - actual) < tolerance,
            $"expected {expected} within {tolerance}, got {actual}");

    // isIconSize is a STRICT `Size < IconSizeThreshold` (36), and it now selects the core ratio as well
    // as nebula complexity — a `<` → `<=` typo would silently revert every Size=36 consumer
    // (PractitionerDirectoryPage, StudioPublicHomePage ×2, PractitionerDetail) back to the small core.
    // 36 and 35 pin both sides of that inequality so the boundary itself is covered, not just interior
    // points either side of it (review finding on PR #5486, flowos-devops).
    [Theory]
    [InlineData(36)]   // PractitionerDirectoryPage / StudioPublicHomePage / PractitionerDetail rows — exactly at the threshold
    [InlineData(48)]   // FlowCard
    [InlineData(64)]   // PractitionerDetail header
    [InlineData(140)]  // profile hero
    public void UnspecifiedCorePortion_ResolvesToTheLargeDefault_AtOrAboveIconThreshold(int size)
    {
        var cut = Render<FlowAvatar>(p => p
            .Add(c => c.FirstLetter, "D")
            .Add(c => c.Size, size));

        // CorePortion=0.85 → coreR=42.5 → outer = min(42.5*1.15, 49) = 48.875, clamped by the viewBox.
        AssertClose(48.875, OuterCoreRadius(cut));
    }

    [Theory]
    [InlineData(35)]  // IconSizeThreshold - 1 — the boundary's other side
    [InlineData(32)]
    public void UnspecifiedCorePortion_StaysAtTheSmallLegacyDefault_BelowIconThreshold(int size)
    {
        var cut = Render<FlowAvatar>(p => p
            .Add(c => c.FirstLetter, "D")
            .Add(c => c.Size, size)); // < IconSizeThreshold (36)

        // CorePortion=0.30 → coreR=15 → outer = min(15*1.15, 49) = 17.25.
        AssertClose(17.2, OuterCoreRadius(cut));
    }

    [Fact]
    public void ExplicitCorePortion_OverridesTheSizeBasedDefault()
    {
        var cut = Render<FlowAvatar>(p => p
            .Add(c => c.FirstLetter, "D")
            .Add(c => c.Size, 48) // would otherwise resolve to the large 0.85 default
            .Add(c => c.CorePortion, 0.30));

        AssertClose(17.2, OuterCoreRadius(cut));
    }

    [Fact]
    public void UnspecifiedCorePortion_ResolvesToTheLargeDefault_ForAPhotoAvatarToo()
    {
        var cut = Render<FlowAvatar>(p => p
            .Add(c => c.FirstLetter, "D")
            .Add(c => c.ImageSrc, "/media/x.jpg")
            .Add(c => c.Size, 48));

        var image = cut.Find("image");
        var width = double.Parse(image.GetAttribute("width")!, System.Globalization.CultureInfo.InvariantCulture);
        AssertClose(85.0, width); // coreR*2 = 42.5*2
    }

    // #4015 — the nebula seed was built from string.GetHashCode(), which .NET randomizes per PROCESS,
    // so an identical person rendered a different nebula after every restart despite the "deterministic
    // per person" contract (avatar-nebula-ring.md, TRC-AVATAR-001). StableHash replaces it with a fixed
    // FNV-1a fold; asserting it against the known FNV-1a value for a literal string is what a
    // GetHashCode()-based seed could never do, since that value changes every run.
    [Theory]
    [InlineData("", 2166136261)]
    [InlineData("D|fire|28", 2015722101)]
    public void StableHash_MatchesFixedFnv1a_NotProcessRandomized(string input, uint expected)
        => Assert.Equal(unchecked((int)expected), FlowAvatar.StableHash(input));

    // ── #4016 — render cache ────────────────────────────────────────────────────────────────────────
    //
    // The cached and freshly-computed nebulas are IDENTICAL by design, so markup alone cannot tell them
    // apart: a "renders the same twice" test passes just as well with the cache deleted. The Hits/Misses
    // counters are what make "a hit skips the Random walk" observable, and every assertion below pairs a
    // hit claim with the miss that proves the counter can answer the other way.

    private static readonly Dictionary<string, double> BaseDisciplines =
        new() { ["wood"] = 1.0, ["fire"] = 0.6 };

    private FlowAvatarNebulaCache Cache => Services.GetRequiredService<FlowAvatarNebulaCache>();

    private IRenderedComponent<FlowAvatar> RenderAvatar(
        string letter = "D",
        IReadOnlyDictionary<string, double>? disciplines = null,
        int practice = 80,
        int size = 96,
        double trust = 0.75,
        double corePortion = 0.30,
        bool ambient = false)
        => Render<FlowAvatar>(p => p
            .Add(c => c.FirstLetter, letter)
            .Add(c => c.Disciplines, disciplines ?? BaseDisciplines)
            .Add(c => c.Practice, practice)
            .Add(c => c.Size, size)
            .Add(c => c.Trust, trust)
            .Add(c => c.CorePortion, corePortion)
            .Add(c => c.Ambient, ambient));

    // Every procedurally generated attribute, in render order — the whole of what Build() produces.
    private static List<string> Nebula(IRenderedComponent<FlowAvatar> cut)
        => cut.FindAll("path")
            .Select(p => string.Join('|', p.GetAttribute("d"), p.GetAttribute("stroke"),
                p.GetAttribute("stroke-width"), p.GetAttribute("stroke-opacity")))
            .Concat(cut.FindAll("g[filter*='nbf'] circle")
                .Select(c => string.Join('|', c.GetAttribute("cx"), c.GetAttribute("cy"),
                    c.GetAttribute("r"), c.GetAttribute("fill"), c.GetAttribute("fill-opacity"))))
            .ToList();

    [Fact]
    public void RepeatedSeed_HitsTheCache_AndRendersIdenticallyToTheFreshlyComputedNebula()
    {
        var fresh = Nebula(RenderAvatar());
        Assert.Equal(1L, Cache.Misses);
        Assert.Equal(0L, Cache.Hits);
        Assert.NotEmpty(fresh);

        var cached = Nebula(RenderAvatar());
        Assert.Equal(1L, Cache.Hits);
        Assert.Equal(1L, Cache.Misses); // the second render entered no Random walk
        Assert.Equal(fresh, cached);
    }

    // Size enters the key only through the icon-size threshold, so every above-threshold size shares one
    // entry. This is where the hits come from — without it a feed at three sizes would miss three times.
    [Fact]
    public void SizesAboveTheIconThreshold_ShareOneCacheEntry()
    {
        var at96 = Nebula(RenderAvatar(size: 96));
        var at48 = Nebula(RenderAvatar(size: 48));

        Assert.Equal(1L, Cache.Misses);
        Assert.Equal(1L, Cache.Hits);
        Assert.Equal(at96, at48);
    }

    // The key must carry every input BuildNebula reads, which is strictly MORE than the RNG seed
    // (initial, discipline keys, practice). Keyed on the seed alone, the four cases below would collide
    // and serve one caller the other's nebula — a hero showing a feed row's, or a rename showing the old
    // name's. Each case asserts a MISS, i.e. that the key told them apart.
    [Theory]
    [InlineData("initial")]      // display-name change
    [InlineData("discipline-set")]
    [InlineData("discipline-weight")] // same keys, different weights — absent from the seed
    [InlineData("practice")]     // mastery increment
    [InlineData("trust")]        // absent from the seed
    [InlineData("core-portion")] // the profile-hero deviation — absent from the seed
    [InlineData("ambient")]      // absent from the seed
    [InlineData("icon-size")]    // crossing IconSizeThreshold
    public void ChangingAnyInputTheBuilderReads_MissesTheCache(string variant)
    {
        RenderAvatar();
        Assert.Equal(1L, Cache.Misses);

        _ = variant switch
        {
            "initial" => RenderAvatar(letter: "Z"),
            "discipline-set" => RenderAvatar(disciplines: new Dictionary<string, double> { ["wood"] = 1.0, ["water"] = 0.6 }),
            "discipline-weight" => RenderAvatar(disciplines: new Dictionary<string, double> { ["wood"] = 1.0, ["fire"] = 0.9 }),
            "practice" => RenderAvatar(practice: 81),
            "trust" => RenderAvatar(trust: 0.20),
            "core-portion" => RenderAvatar(corePortion: 0.85),
            "ambient" => RenderAvatar(ambient: true),
            "icon-size" => RenderAvatar(size: 32),
            _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, "unknown variant")
        };

        Assert.Equal(2L, Cache.Misses);
        Assert.Equal(0L, Cache.Hits);
    }

    // #13784 — js/photo-fallback.js draws the letter in place of a photo that did not load.
    [Fact]
    public void APhoto_CarriesTheLetterForWhenItDoesNotLoad()
    {
        var cut = Render<FlowAvatar>(p => p.Add(c => c.FirstLetter, "К").Add(c => c.ImageSrc, "/media/p.face"));

        Assert.Equal("К", cut.Find("image").GetAttribute("data-initials"));
    }
}
