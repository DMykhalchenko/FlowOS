using System.Globalization;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// #5711 — `_sw` interpolated its stroke-width with the AMBIENT culture, so on uk-UA (the default) the
// value rendered with a decimal comma ("1,95"), which is not a valid SVG length: the browser drops the
// attribute and every stroked icon falls back to the default width of 1. Pinned directly against the
// rendered attribute, not just the format-string source, because a naive future edit to `_sw` could
// reintroduce the ambient-culture separator without touching the invariant-culture keyword.
public sealed class FlowIconTests : FlowOSTestContext
{
    [Fact]
    public void StrokeWidth_UsesTheInvariantSeparator_UnderUkrainianCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("uk-UA");

            // Size=20 is the "md" tier (Size <= 18 is false): (1.5 * 24.0 / 20) = 1.8 — fractional, so
            // it exercises the ":F2" path this bug lives in rather than a value that happens to round
            // to a whole number.
            var cut = Render<FlowIcon>(p => p.Add(x => x.Name, "search").Add(x => x.Size, 20));
            var strokeWidth = cut.Find("svg").GetAttribute("stroke-width")!;

            Assert.DoesNotContain(",", strokeWidth);
            Assert.Equal(1.8, double.Parse(strokeWidth, CultureInfo.InvariantCulture), precision: 2);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
