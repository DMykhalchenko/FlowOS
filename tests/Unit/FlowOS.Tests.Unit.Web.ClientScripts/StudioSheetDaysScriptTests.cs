// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// <summary>#7603 (DEC-330, D39-G1) — `studio-sheets.js` moves the schedule sheet of a public space to the neighbouring day on a horizontal swipe over the strip of days
/// or the list of classes. Jint runs the SHIPPED file against a stub that only lets it load; the rule of which day a drag lands on is the pure function it exposes.
/// What this cannot show: that a finger on a phone delivers `touchstart`/`touchend` to the document — that is the live pass.</summary>
public sealed class StudioSheetDaysScriptTests
{
    private static readonly string[] Days = ["2026-12-11", "2026-12-12", "2026-12-13"];

    private readonly Engine _js = Load();

    private string? Neighbour(string current, double dx, double dy)
    {
        _js.SetValue("isosJson", System.Text.Json.JsonSerializer.Serialize(Days));
        _js.SetValue("current", current);
        _js.SetValue("dx", dx);
        _js.SetValue("dy", dy);
        var result = _js.Evaluate("window.flowosStudioSheetDays.neighbour(JSON.parse(isosJson), current, dx, dy)");
        return result.IsNull() ? null : result.AsString();
    }

    [Fact]
    public void ASwipeLeft_GoesToTheNextDay() => Assert.Equal("2026-12-12", Neighbour("2026-12-11", -90, 4));

    [Fact]
    public void ASwipeRight_GoesToThePreviousDay() => Assert.Equal("2026-12-11", Neighbour("2026-12-12", 90, -6));

    [Fact]
    public void AtTheLastDay_ASwipeLeft_DoesNothing() => Assert.Null(Neighbour("2026-12-13", -120, 0));

    [Fact]
    public void AtTheFirstDay_ASwipeRight_DoesNothing() => Assert.Null(Neighbour("2026-12-11", 120, 0));

    [Theory]
    [InlineData(-59, 0)]
    [InlineData(-120, 90)]
    [InlineData(-90, 80)]
    [InlineData(4, 130)]
    public void ADragThatIsShortOrNotDominantlyHorizontal_IsNotAPageTurn(double dx, double dy)
        => Assert.Null(Neighbour("2026-12-12", dx, dy));

    [Fact]
    public void ADayThatIsNotInTheStrip_MovesNowhere() => Assert.Null(Neighbour("2026-12-30", -120, 0));

    private static Engine Load()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/studio-sheets.js";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
            {
                var engine = new Engine();
                engine.Execute("var window = { addEventListener: function () {} }; var document = { addEventListener: function () {} };");
                engine.Execute(File.ReadAllText(candidate));
                return engine;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException($"{relative} was not found above {AppContext.BaseDirectory}.");
    }
}
