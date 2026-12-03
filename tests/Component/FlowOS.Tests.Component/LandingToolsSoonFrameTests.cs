// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7564 (DEC-308 item 2): no «незабаром» tool is drawn with a solid frame. Two halves, because neither proves the other: the
// render puts the soon class on exactly the plates the catalogue marks soon (so the mark is data, and moving it moves the page),
// and the stylesheet gives that class the board's dashed, unfilled frame from 1024 px (LandingFeatures; the phone rows of
// LandingPhoneFeatures have no frame, only the dim colour). Deleting the dashed rule turned the existing tests no colour at all.
public sealed class LandingToolsSoonFrameTests : FlowOSTestContext
{
    private static readonly ReleaseFlag[] AllTheToolsFlags =
    [
        ReleaseFlags.LeasingFindHall, ReleaseFlags.IntegrationsGoogleMeetLink, ReleaseFlags.SchedulingMinBookingsCancel,
        ReleaseFlags.IntegrationsAirAlarmSource, ReleaseFlags.ClassesCatalogue, ReleaseFlags.IntegrationsGoogleBusinessProfile,
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePlatesDrawnSoon_AreExactlyTheToolsTheCatalogueMarksSoon(bool flagsOn)
    {
        var on = flagsOn ? AllTheToolsFlags : [];
        Services.AddSingleton<IReleaseFlagGate>(new FixedGate(on));

        var plates = Render<LandingTools>().FindAll(".lt-tool");

        var expected = LandingToolCatalogue.All
            .Where(t => t.ShownWith is not { } shown || on.Contains(shown))
            .Select(t => t.Soon || (t.SoonUntil is { } until && !on.Contains(until)))
            .ToList();
        Assert.Equal(expected.Count, plates.Count);
        Assert.Contains(true, expected);
        Assert.Equal(expected, plates.Select(p => p.ClassList.Contains("lt-tool--soon")));
    }

    [Fact]
    public void FromTheDesktopWidth_ASoonPlate_HasADashedUnfilledFrame_AndEveryOtherPlateASolidOne()
    {
        var desk = MediaBlock(ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "LandingTools.razor.css"), "(min-width: 1024px)");

        var plate = Rule(desk, @"\.lt-tool,\s*\.lt-tool--wide-only\s*\{");
        Assert.Matches(@"border:\s*1px solid", plate);

        var soon = Rule(desk, @"\.lt-tool--soon\s*\{");
        Assert.Matches(@"border:\s*1px dashed", soon);
        Assert.DoesNotMatch(@"border[a-z-]*:\s*[^;]*\bsolid\b", soon);
        Assert.Matches(@"background:\s*transparent", soon);
    }

    private sealed class FixedGate(ReleaseFlag[] on) : IReleaseFlagGate
    {
        public bool IsEnabled(ReleaseFlag flag) => on.Contains(flag);
    }

    private static string MediaBlock(string css, string query)
    {
        var start = css.IndexOf("@media " + query, StringComparison.Ordinal);
        Assert.True(start >= 0, $"@media {query} not found");
        var open = css.IndexOf('{', start);
        var depth = 0;
        for (var i = open; i < css.Length; i++)
        {
            depth += css[i] switch { '{' => 1, '}' => -1, _ => 0 };
            if (depth == 0)
                return css[(open + 1)..i];
        }

        Assert.Fail($"@media {query} is not closed");
        return string.Empty;
    }

    private static string Rule(string css, string selectorPattern)
    {
        var m = Regex.Match(css, selectorPattern + @"(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found");
        return m.Groups["body"].Value;
    }

    private static string ReadCss(params string[] path)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        return Regex.Replace(File.ReadAllText(Path.Combine([dir!, .. path])), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
