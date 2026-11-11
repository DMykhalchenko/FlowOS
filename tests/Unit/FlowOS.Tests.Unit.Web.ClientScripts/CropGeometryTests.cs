using System.Text.Json;
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #3078 — the FlowUpload crop's geometry, executed as the SHIPPED JavaScript.
///
/// Why a JS interpreter rather than a C# port: a port is a second implementation, and the moment the two
/// disagree the tests describe code nobody runs. Jint runs `wwwroot/js/crop-geometry.js` itself, inside the
/// ordinary `dotnet test` gate — so this needs no new CI step, which matters because the pipeline is
/// restore/build/test and adding a step is somebody else's work (flowos-ops#797 shows how long a missing
/// step can go unnoticed). A test that is written but not gated is the defect this task exists to remove.
///
/// What this canNOT cover, stated so nobody reads more into a green run: that the browser applies the
/// geometry, that a drag delivers, that the canvas encodes the right bytes. Those live in
/// `.claude/skills/verify/scripts/crop-claims.js` against a real browser. This file covers the arithmetic, which is
/// exactly the half that shipped wrong in #3072 with every gate green.
public sealed class CropGeometryTests
{
    private readonly Engine _js = LoadShippedGeometry();

    // The 4:3 photo and 1:1 avatar frame from the #3072 live verification, so the numbers here and in
    // crop-claims.js describe the same case and can be compared by hand.
    private const double SourceW = 1200, SourceH = 800;
    private const double FrameW = 366, FrameH = 366;

    [Fact]
    public void ByDefault_ThePhotoOpensAtCover_TheMostOfItTheFrameCanShow()
    {
        var f = Frame(FrameW, FrameH, SourceW, SourceH, cx: 0.5, cy: 0.5, z: 1);

        Assert.Equal(f.Cover, f.Scale, 10);
        Assert.Equal(1, f.Z, 10);
    }

    // THE #3072 invariant. A source at least as large as the frame must never be enlarged: past 1:1 the
    // canvas is inventing pixels. Asserted at the CEILING, not the default — the default was never the
    // problem, the defect appeared once the person framed tightly.
    [Fact]
    public void ASourceLargerThanTheFrame_IsNeverEnlarged_EvenAtMaximumZoom()
    {
        var f = Frame(FrameW, FrameH, SourceW, SourceH, cx: 0.5, cy: 0.5, z: 1_000);

        Assert.True(f.Scale <= 1.0 + 1e-9, $"scale {f.Scale} exceeds 1:1 of the source");
        Assert.Equal(1.0 / f.Cover, f.ZMax, 10);
    }

    // The honest boundary of the claim above, and it is NOT "never magnifies". A photo smaller than the
    // frame cannot fill it without being scaled up — that is geometry, not a decision. What the control
    // owes here is that it magnifies by exactly what filling requires and NOT ONE STEP MORE, so the rail
    // offers no zoom at all (zMax == 1). Without this test the suite would state a rule the code cannot
    // keep, and the first person to upload a small photo would be told the tests were wrong.
    [Fact]
    public void ASourceSmallerThanTheFrame_IsEnlargedOnlyAsMuchAsFillingRequires_AndOffersNoZoom()
    {
        var f = Frame(FrameW, FrameH, sourceW: 200, sourceH: 150, cx: 0.5, cy: 0.5, z: 1_000);

        Assert.True(f.Cover > 1, "precondition: this source must be smaller than the frame");
        Assert.Equal(1, f.ZMax, 10);
        Assert.Equal(f.Cover, f.Scale, 10);
    }

    // The defect in one assertion: choosing what is in focus must move the photo and change nothing about
    // its size. In the shipped-and-broken version these were the same gesture.
    [Fact]
    public void Panning_MovesThePhoto_AndNeverResizesIt()
    {
        var centred = Frame(FrameW, FrameH, SourceW, SourceH, cx: 0.5, cy: 0.5, z: 1);
        var panned = Frame(FrameW, FrameH, SourceW, SourceH, cx: 0.75, cy: 0.5, z: 1);

        Assert.Equal(centred.Dw, panned.Dw, 10);
        Assert.Equal(centred.Dh, panned.Dh, 10);
        Assert.Equal(centred.Scale, panned.Scale, 10);
        Assert.NotEqual(centred.Left, panned.Left);
    }

    [Theory]
    [InlineData(0.5, 0.5)]
    [InlineData(0.0, 0.0)]
    [InlineData(1.0, 1.0)]
    [InlineData(-5.0, 9.0)]   // out of range on purpose: a drag past the edge must not tear a gap open
    public void TheFrameIsAlwaysFullyCovered_WhateverTheFocalPoint(double cx, double cy)
    {
        var f = Frame(FrameW, FrameH, SourceW, SourceH, cx, cy, z: 1);

        Assert.True(f.Left <= 1e-9, $"left {f.Left} leaves a gap on the left");
        Assert.True(f.Top <= 1e-9, $"top {f.Top} leaves a gap at the top");
        Assert.True(f.Left + f.Dw >= FrameW - 1e-9, "the photo stops short of the right edge");
        Assert.True(f.Top + f.Dh >= FrameH - 1e-9, "the photo stops short of the bottom edge");
    }

    // The uploaded bytes. `sw`/`sh` are in SOURCE pixels, which is what makes the result an extract of the
    // photo rather than an enlargement of part of it.
    [Fact]
    public void TheUploadedRegion_IsTheFramedAreaInSourcePixels_AndStaysInsideTheSource()
    {
        var f = Frame(FrameW, FrameH, SourceW, SourceH, cx: 0.5, cy: 0.5, z: 1);
        var r = SourceRect(FrameW, FrameH, SourceW, SourceH, f.Scale, f.Left, f.Top);

        Assert.Equal(FrameW / f.Scale, r.Sw, 6);
        Assert.Equal(FrameH / f.Scale, r.Sh, 6);
        Assert.True(r.Sx >= 0 && r.Sy >= 0, "the region starts outside the source");
        Assert.True(r.Sx + r.Sw <= SourceW + 1e-6, "the region runs past the source's right edge");
        Assert.True(r.Sy + r.Sh <= SourceH + 1e-6, "the region runs past the source's bottom edge");

        // 1200x800 framed 1:1 at cover ⇒ the full height and an 800-wide slice of the width.
        Assert.Equal(800, r.Sw, 6);
        Assert.Equal(800, r.Sh, 6);
    }

    // A pan that ran past the edge must not leave the focal point storing a position the photo is not in:
    // the returned cx/cy are re-derived from where it actually landed, so the next drag starts from there
    // rather than travelling back through an invisible banked-up offset first.
    [Fact]
    public void AFocalPointDraggedPastTheEdge_ComesBackAsWhereThePhotoActuallyIs()
    {
        var f = Frame(FrameW, FrameH, SourceW, SourceH, cx: 5.0, cy: 0.5, z: 1);

        Assert.InRange(f.Cx, 0.0, 1.0);
        var again = Frame(FrameW, FrameH, SourceW, SourceH, f.Cx, f.Cy, f.Z);
        Assert.Equal(f.Left, again.Left, 9);
        Assert.Equal(f.Top, again.Top, 9);
    }


    // #9156 — rotate. One quarter turn counter-clockwise takes the source's top-right corner to the top-left
    // of the oriented picture, whose size is the source's swapped. Asserted on corners, not on the matrix
    // numbers, so the test states what a person sees and not how the canvas is told to draw it.
    [Fact]
    public void AQuarterTurn_SwapsTheSize_AndTakesTheTopRightCornerToTheTopLeft()
    {
        var m = Matrix(SourceW, SourceH, rot: 1, flip: false);

        Assert.Equal(SourceH, m.W, 9);
        Assert.Equal(SourceW, m.H, 9);
        Assert.Equal((0.0, 0.0), Map(m, SourceW, 0));
        Assert.Equal((0.0, SourceW), Map(m, 0, 0));
        Assert.Equal((SourceH, 0.0), Map(m, SourceW, SourceH));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(-1, false)]
    [InlineData(4, true)]
    public void EveryOrientation_KeepsTheSourceInsideItsOrientedPicture(int rot, bool flip)
    {
        var m = Matrix(SourceW, SourceH, rot, flip);

        foreach (var (x, y) in new[] { (0.0, 0.0), (SourceW, 0.0), (0.0, SourceH), (SourceW, SourceH) })
        {
            var (mx, my) = Map(m, x, y);
            Assert.InRange(mx, -1e-9, m.W + 1e-9);
            Assert.InRange(my, -1e-9, m.H + 1e-9);
        }
    }

    [Fact]
    public void FourQuarterTurns_ReturnToTheStart()
    {
        var m = Matrix(SourceW, SourceH, rot: 4, flip: false);

        Assert.Equal((0.0, 0.0), Map(m, 0, 0));
        Assert.Equal((SourceW, SourceH), Map(m, SourceW, SourceH));
    }

    // Flip is a mirror in the ORIENTED picture, left to right, whatever the turn.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AFlip_MirrorsTheOrientedPictureLeftToRight(int rot)
    {
        var plain = Matrix(SourceW, SourceH, rot, flip: false);
        var flipped = Matrix(SourceW, SourceH, rot, flip: true);

        var (px, py) = Map(plain, 300, 100);
        var (fx, fy) = Map(flipped, 300, 100);

        Assert.Equal(plain.W - px, fx, 9);
        Assert.Equal(py, fy, 9);
    }

    [Fact]
    public void TheFocalPoint_FollowsTheTurnAndTheMirror_SoTheViewedPartStaysInFrame()
    {
        // the source's top-right (cx 1, cy 0) is the oriented top-left (0, 0) after a quarter turn
        var turned = Eval<FocalResult>("flowosCropGeometry.rotateFocal(1, 0)");
        Assert.Equal(0, turned.Cx, 9);
        Assert.Equal(0, turned.Cy, 9);

        var mirrored = Eval<FocalResult>("flowosCropGeometry.flipFocal(0.2, 0.7)");
        Assert.Equal(0.8, mirrored.Cx, 9);
        Assert.Equal(0.7, mirrored.Cy, 9);
    }

    // After a turn the zoom floor and the frame are computed from the ORIENTED size: a landscape photo turned
    // onto its side must fill a landscape frame from its (now tall) picture, not from the old dimensions.
    [Fact]
    public void ARotatedPhoto_IsFramedFromItsOrientedSize()
    {
        var o = Eval<OrientResult>($"flowosCropGeometry.orient({N(SourceW)}, {N(SourceH)}, 1)");
        var f = Frame(FrameW, FrameH, o.NW, o.NH, cx: 0.5, cy: 0.5, z: 1);

        Assert.Equal(SourceH, o.NW, 9);
        Assert.Equal(SourceW, o.NH, 9);
        Assert.Equal(FrameW / SourceH, f.Cover, 9);
    }

    // #9156 — the adjustable frame. A corner dragged outward widens the proportion; the bounds keep the
    // frame from collapsing into a sliver.
    [Fact]
    public void DraggingACornerOutwards_ChangesTheFrameProportion()
    {
        var wider = Eval<double>("flowosCropGeometry.frameRatio(300, 300, 60, 0, 1, 1)");
        var taller = Eval<double>("flowosCropGeometry.frameRatio(300, 300, 0, 60, 1, 1)");
        var leftEdge = Eval<double>("flowosCropGeometry.frameRatio(300, 300, -60, 0, -1, -1)");

        Assert.Equal(360.0 / 300.0, wider, 9);
        Assert.Equal(300.0 / 360.0, taller, 9);
        Assert.Equal(360.0 / 300.0, leftEdge, 9);
    }

    [Fact]
    public void TheAdjustableFrame_NeverCollapsesBelowOneToThree_OrAboveThreeToOne()
    {
        Assert.Equal(3, Eval<double>("flowosCropGeometry.frameRatio(300, 300, 5000, 0, 1, 1)"), 9);
        Assert.Equal(1.0 / 3.0, Eval<double>("flowosCropGeometry.frameRatio(300, 300, 0, 5000, 1, 1)"), 9);
        Assert.Equal(1.0 / 3.0, Eval<double>("flowosCropGeometry.frameRatio(300, 300, -5000, 0, 1, 1)"), 9);
    }

    [Fact]
    public void AFreeFrame_StillRespectsTheOneToOneCeiling_WhateverItsProportion()
    {
        var ratio = Eval<double>("flowosCropGeometry.frameRatio(366, 366, 120, 0, 1, 1)");
        var f = Frame(FrameW, FrameW / ratio, SourceW, SourceH, cx: 0.5, cy: 0.5, z: 1_000);

        Assert.True(f.Scale <= 1.0 + 1e-9, $"scale {f.Scale} exceeds 1:1 of the source");
    }

    // #9156 — wheel and pinch zoom.
    [Fact]
    public void TheWheel_ZoomsInScrollingUp_AndOutScrollingDown_AndNotchesAgree()
    {
        Assert.True(Eval<double>("flowosCropGeometry.wheelFactor(-100, 0)") > 1);
        Assert.True(Eval<double>("flowosCropGeometry.wheelFactor(100, 0)") < 1);
        Assert.Equal(
            Eval<double>("flowosCropGeometry.wheelFactor(48, 0)"),
            Eval<double>("flowosCropGeometry.wheelFactor(3, 1)"), 9);
        Assert.Equal(1, Eval<double>("flowosCropGeometry.wheelFactor(NaN, 0)"), 9);
    }

    [Fact]
    public void APinch_ScalesTheZoomByTheChangeInFingerSpread()
    {
        Assert.Equal(2.0, Eval<double>("flowosCropGeometry.pinchZoom(1, 100, 200)"), 9);
        Assert.Equal(1.5, Eval<double>("flowosCropGeometry.pinchZoom(3, 200, 100)"), 9);
        Assert.Equal(1.7, Eval<double>("flowosCropGeometry.pinchZoom(1.7, 0, 100)"), 9);
    }

    // #9156 — keyboard. The photo follows the arrow, so the focal point moves the other way.
    [Theory]
    [InlineData("ArrowLeft", 0.02, 0.0, 1.0)]
    [InlineData("ArrowRight", -0.02, 0.0, 1.0)]
    [InlineData("ArrowUp", 0.0, 0.02, 1.0)]
    [InlineData("ArrowDown", 0.0, -0.02, 1.0)]
    public void AnArrowKey_MovesThePhotoWithIt(string key, double dx, double dy, double zoom)
    {
        var k = Eval<KeyResult>($"flowosCropGeometry.keyStep('{key}', false)");

        Assert.Equal(dx, k.Dx, 9);
        Assert.Equal(dy, k.Dy, 9);
        Assert.Equal(zoom, k.Zoom, 9);
    }

    [Fact]
    public void PlusAndMinus_Zoom_ShiftMakesTheStepsBigger_AndOtherKeysMeanNothing()
    {
        Assert.True(Eval<KeyResult>("flowosCropGeometry.keyStep('+', false)").Zoom > 1);
        Assert.True(Eval<KeyResult>("flowosCropGeometry.keyStep('-', false)").Zoom < 1);
        Assert.Equal(0.1, Eval<KeyResult>("flowosCropGeometry.keyStep('ArrowLeft', true)").Dx, 9);
        Assert.Equal("null", _js.Evaluate("JSON.stringify(flowosCropGeometry.keyStep('a', false))").AsString());
    }

    [Theory]
    [InlineData(8000, 6000, 2560, 0.32)]
    [InlineData(6000, 8000, 2560, 0.32)]
    [InlineData(2000, 1500, 2560, 1)]
    [InlineData(2560, 1000, 2560, 1)]
    public void OutputScale_BringsTheLongerSideToTheLimit_AndNeverEnlarges(double w, double h, double max, double expected)
    {
        var scale = Eval<double>($"flowosCropGeometry.outputScale({N(w)}, {N(h)}, {N(max)})");

        Assert.Equal(expected, scale, 2);
        Assert.True(Math.Max(w, h) * scale <= max + 1e-9);
    }

    private MatrixResult Matrix(double sourceW, double sourceH, int rot, bool flip)
        => Eval<MatrixResult>($"flowosCropGeometry.orientMatrix({N(sourceW)}, {N(sourceH)}, {rot}, {(flip ? "true" : "false")})");

    private static (double X, double Y) Map(MatrixResult m, double x, double y)
        => (Math.Round(m.A * x + m.C * y + m.E, 9) + 0.0, Math.Round(m.B * x + m.D * y + m.F, 9) + 0.0);

    private FrameResult Frame(double frameW, double frameH, double sourceW, double sourceH, double cx, double cy, double z)
        => Eval<FrameResult>($"flowosCropGeometry.frame({{ W:{N(frameW)}, H:{N(frameH)}, NW:{N(sourceW)}, NH:{N(sourceH)}, cx:{N(cx)}, cy:{N(cy)}, z:{N(z)} }})");

    private RectResult SourceRect(double frameW, double frameH, double sourceW, double sourceH, double scale, double left, double top)
        => Eval<RectResult>($"flowosCropGeometry.sourceRect({{ W:{N(frameW)}, H:{N(frameH)}, NW:{N(sourceW)}, NH:{N(sourceH)}, scale:{N(scale)}, left:{N(left)}, top:{N(top)} }})");

    private T Eval<T>(string expression)
    {
        var json = _js.Evaluate($"JSON.stringify({expression})").AsString();
        return JsonSerializer.Deserialize<T>(json, JsonOptions)!;
    }

    private static string N(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// Walks up from the test binary to the repo root. The alternative — copying the .js into the output
    /// via `Content Include` — would test a COPY, and a stale copy is exactly the failure mode that makes
    /// a passing suite meaningless here.
    private static Engine LoadShippedGeometry()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/crop-geometry.js";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
            {
                var engine = new Engine();
                engine.Execute(File.ReadAllText(candidate));
                return engine;
            }

            dir = dir.Parent;
        }

        // Loud, not skipped: a suite that quietly passes when it cannot find the code under test is worse
        // than no suite, because everyone believes it ran.
        throw new InvalidOperationException($"could not locate {relative} above {AppContext.BaseDirectory}");
    }

    private sealed record FrameResult(double Cover, double ZMax, double Z, double Scale, double Dw, double Dh, double Left, double Top, double Cx, double Cy);

    private sealed record MatrixResult(double A, double B, double C, double D, double E, double F, double W, double H);

    private sealed record FocalResult(double Cx, double Cy);

    private sealed record OrientResult(double NW, double NH);

    private sealed record KeyResult(double Dx, double Dy, double Zoom);

    private sealed record RectResult(double Sx, double Sy, double Sw, double Sh);
}
