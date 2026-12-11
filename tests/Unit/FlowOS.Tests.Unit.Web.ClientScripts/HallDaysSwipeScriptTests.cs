// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// <summary>#7603 (DEC-330, D39-G1) — `hall-days-swipe.js` decides which way a drag over the days of «Зали» turns the day. Jint runs the SHIPPED ES module; the rule is its exported
/// `direction`, the same numbers as the strip of the schedule sheet (`StudioSheetDaysScriptTests`). What this cannot show: that a finger delivers `touchstart`/`touchend` to the
/// element — that is the live pass.</summary>
public sealed class HallDaysSwipeScriptTests
{
    private readonly Engine _js = Load();

    private int Direction(double dx, double dy)
    {
        _js.SetValue("dx", dx);
        _js.SetValue("dy", dy);
        return (int)_js.Evaluate("hallDays.direction(dx, dy)").AsNumber();
    }

    [Fact]
    public void ASwipeLeft_TurnsToTheNextDay() => Assert.Equal(1, Direction(-90, 4));

    [Fact]
    public void ASwipeRight_TurnsToThePreviousDay() => Assert.Equal(-1, Direction(90, -6));

    [Theory]
    [InlineData(-59, 0)]
    [InlineData(59, 0)]
    [InlineData(-120, 90)]
    [InlineData(-90, 80)]
    [InlineData(4, 130)]
    public void ADragThatIsShortOrNotDominantlyHorizontal_TurnsNothing(double dx, double dy)
        => Assert.Equal(0, Direction(dx, dy));

    private static Engine Load()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/hall-days-swipe.js";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
            {
                var engine = new Engine();
                engine.Modules.Add("hallDays", File.ReadAllText(candidate));
                engine.SetValue("hallDays", engine.Modules.Import("hallDays"));
                return engine;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException($"{relative} was not found above {AppContext.BaseDirectory}.");
    }
}
