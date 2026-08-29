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

    private sealed record RectResult(double Sx, double Sy, double Sw, double Sh);
}
