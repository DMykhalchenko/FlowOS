// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// <summary>#7603 (D39-G2, board MotionSheetFull) — `sheet-swipe.js` decides what a vertical drag that ended on a sheet does: close it, pull it up to the full screen, or bring a pulled-up one back to its height.
/// Jint runs the SHIPPED ES module and calls its exported `verdict`. What this cannot show: that a finger delivers the touches to the sheet, that the CSS state fills the screen, or that «Назад», Esc
/// and the scrim still close a raised sheet (they act on the component, not on this rule) — that is the live pass.</summary>
public sealed class SheetPullUpScriptTests
{
    private readonly Engine _js = Load();

    private string? Verdict(double dx, double dy, bool raised = false, bool overflows = true, bool fromHead = true)
    {
        _js.SetValue("dx", dx);
        _js.SetValue("dy", dy);
        _js.SetValue("raised", raised);
        _js.SetValue("overflows", overflows);
        _js.SetValue("fromHead", fromHead);
        var result = _js.Evaluate("sheet.verdict(dx, dy, raised, overflows, fromHead)");
        return result.IsNull() ? null : result.AsString();
    }

    [Fact]
    public void AnUpwardDragOnTheHandleOfAnOverflowingSheet_RaisesIt() => Assert.Equal("raise", Verdict(3, -70));

    [Fact]
    public void AnUpwardDragOnContent_NeverRaises_ItIsAScroll() => Assert.Null(Verdict(3, -70, fromHead: false));

    [Fact]
    public void AnUpwardDragOnASheetThatFits_RaisesNothing() => Assert.Null(Verdict(3, -70, overflows: false));

    [Fact]
    public void AnUpwardDragOnARaisedSheet_DoesNothing() => Assert.Null(Verdict(3, -70, raised: true));

    [Fact]
    public void ADownwardDrag_ClosesASheetAtItsUsualHeight() => Assert.Equal("close", Verdict(2, 90));

    [Fact]
    public void ADownwardDrag_OnARaisedSheet_BringsItBackFirst_ThenTheNextOneCloses()
    {
        Assert.Equal("lower", Verdict(2, 90, raised: true));
        Assert.Equal("close", Verdict(2, 90, raised: false));
    }

    [Theory]
    [InlineData(0, -39)]
    [InlineData(0, 59)]
    [InlineData(80, -70)]
    [InlineData(90, 90)]
    public void AShortOrNotDominantlyVerticalDrag_DoesNothing(double dx, double dy) => Assert.Null(Verdict(dx, dy));

    // #13048: a downward pull on a sheet whose content stands at its top makes iOS fire `scroll` with a scrollTop at or below 0 (the rubber band); that is not a scroll of the content, and counting it
    // made the swipe need a second try.
    [Theory]
    [InlineData(0, false)]
    [InlineData(-12, false)]
    [InlineData(1, true)]
    [InlineData(240, true)]
    public void OnlyContentThatMovedDownFromItsTop_IsAScroll(double scrollTop, bool expected)
    {
        _js.SetValue("top", scrollTop);

        Assert.Equal(expected, _js.Evaluate("sheet.isContentScroll(top)").AsBoolean());
    }

    [Fact]
    public void AScrollEventWithoutAScrollTop_IsNotAScroll() => Assert.False(_js.Evaluate("sheet.isContentScroll(undefined)").AsBoolean());

    // D52-K18 (#13548): what a sheet that followed the finger does when let go — past 60 px or thrown down closes, anything else goes back.
    [Theory]
    [InlineData(60, 0.0, true)]
    [InlineData(59, 0.1, false)]
    [InlineData(30, 0.9, true)]
    [InlineData(20, 3.0, false)]
    [InlineData(40, -1.0, false)]
    public void ASheetLetGo_ClosesPastTheLineOrOnAThrow(double dy, double speed, bool closes)
    {
        _js.SetValue("dy", dy);
        _js.SetValue("speed", speed);

        Assert.Equal(closes, _js.Evaluate("sheet.releaseCloses(dy, speed)").AsBoolean());
    }

    private static Engine Load()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/sheet-swipe.js";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
            {
                var engine = new Engine();
                engine.Modules.Add("sheet", File.ReadAllText(candidate));
                engine.SetValue("sheet", engine.Modules.Import("sheet"));
                return engine;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException($"{relative} was not found above {AppContext.BaseDirectory}.");
    }
}
