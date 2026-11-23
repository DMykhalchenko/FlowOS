using FlowOS.UI.E2E.Tests.Infrastructure.Help;
using FlowOS.Web.Help;

namespace FlowOS.UI.E2E.Tests.Scenarios;

// #9893 (D52-H3) — the arithmetic of the help pictures. Pure: no browser, runs in every gate.
public sealed class HelpCaptureGeometryTests
{
    [Fact]
    public void ClipAround_CentresASquareOnTheControl()
    {
        var clip = HelpCaptureGeometry.ClipAround(new Box(600, 400, 100, 40), 1440, 900);

        Assert.Equal(new Box(455, 225, 390, 390), clip);
    }

    [Fact]
    public void ClipAround_StaysInsideTheViewport_AtEveryEdge()
    {
        Assert.Equal(new Box(0, 0, 390, 390), HelpCaptureGeometry.ClipAround(new Box(2, 3, 40, 40), 1440, 900));
        Assert.Equal(new Box(1050, 510, 390, 390), HelpCaptureGeometry.ClipAround(new Box(1400, 880, 40, 20), 1440, 900));
    }

    [Fact]
    public void ClipAround_AControlWiderThanTheClipIsWholeInThePicture()
    {
        var element = new Box(120, 326, 1200, 110);

        var clip = HelpCaptureGeometry.ClipAround(element, 1440, 900);

        Assert.True(clip.X <= element.X && clip.Right >= element.Right);
        Assert.True(clip.Y <= element.Y && clip.Bottom >= element.Bottom);
        Assert.Equal(390, clip.Height);
    }

    [Theory]
    [InlineData(390, 390, 2)]
    [InlineData(400, 300, 2)]
    [InlineData(401, 300, 1)]
    [InlineData(1232, 390, 1)]
    public void ScaleFor_KeepsALargePictureAtOnePixelPerCssPixel(int width, int height, int expected) =>
        Assert.Equal(expected, HelpCaptureGeometry.ScaleFor(new Box(0, 0, width, height), deviceScale: 2));

    [Fact]
    public void ClipAround_NeverExceedsAPhoneViewport()
    {
        var clip = HelpCaptureGeometry.ClipAround(new Box(300, 70, 44, 44), 390, 844);

        Assert.Equal(390, clip.Width);
        Assert.Equal(0, clip.X);
        Assert.InRange(clip.Y, 0, 844 - 390);
    }

    [Fact]
    public void MarkerIn_IsTheControlsRectangleRelativeToTheClip_TimesTheScale()
    {
        var element = new Box(600, 400, 100, 40);
        var clip = HelpCaptureGeometry.ClipAround(element, 1440, 900);

        var marker = HelpCaptureGeometry.MarkerIn(element, clip, scale: 2);

        Assert.Equal(new HelpShotMarker(290, 350, 200, 80), marker);
    }

    [Fact]
    public void MarkerIn_TheCentreOfTheMarkerIsTheCentreOfTheControlInThePicture()
    {
        var element = new Box(1300, 700, 60, 30);
        var clip = HelpCaptureGeometry.ClipAround(element, 1440, 900);

        var marker = HelpCaptureGeometry.MarkerIn(element, clip, scale: 2);

        var centreInPictureX = (element.X + (element.Width / 2) - clip.X) * 2;
        var centreInPictureY = (element.Y + (element.Height / 2) - clip.Y) * 2;
        Assert.Equal(centreInPictureX, marker.X + (marker.Width / 2.0), precision: 0);
        Assert.Equal(centreInPictureY, marker.Y + (marker.Height / 2.0), precision: 0);
    }

    [Fact]
    public void MarkerIn_AControlLargerThanTheClipIsClampedToThePicture()
    {
        var element = new Box(-50, -50, 2000, 2000);
        var clip = new Box(0, 0, 390, 390);

        var marker = HelpCaptureGeometry.MarkerIn(element, clip, scale: 2);

        Assert.Equal(new HelpShotMarker(0, 0, 780, 780), marker);
    }

    [Theory]
    [InlineData(2026, 11, 9, "2026-W46")]
    [InlineData(2026, 11, 15, "2026-W46")]
    [InlineData(2026, 11, 16, "2026-W47")]
    [InlineData(2027, 1, 1, "2026-W53")]
    public void Window_IsTheIsoWeek(int year, int month, int day, string expected) =>
        Assert.Equal(expected, HelpCaptureWindow.Label(new DateOnly(year, month, day)));

    [Fact]
    public void Merge_ReplacesTheRetakenArticlesAndKeepsTheOthers()
    {
        var old = new HelpShotManifest("2026-W45", "aaa", DateTimeOffset.UnixEpoch,
        [
            Shot("a", 1, 390, "light", "a-old.jpg"),
            Shot("b", 1, 390, "light", "b-old.jpg"),
        ]);

        var merged = HelpManifestWriter.Merge(old, "2026-W46", "bbb", DateTimeOffset.UnixEpoch.AddDays(7), [Shot("a", 1, 390, "light", "a-new.jpg")]);

        Assert.Equal("2026-W46", merged.Window);
        Assert.Equal("bbb", merged.Commit);
        Assert.Equal(["a-new.jpg", "b-old.jpg"], merged.Shots.Select(s => s.File));
    }

    [Fact]
    public void Merge_EveryPictureKeepsTheCommitItWasTakenAt_APartialRunDoesNotRestampTheOthers()
    {
        var old = new HelpShotManifest("2026-W45", "aaa", DateTimeOffset.UnixEpoch,
        [
            Shot("a", 1, 390, "light", "a-old.jpg"),
            Shot("b", 1, 390, "light", "b-old.jpg"),
            Shot("c", 1, 390, "light", "c-old.jpg") with { Commit = "ccc" },
        ]);

        var merged = HelpManifestWriter.Merge(old, "2026-W46", "bbb", DateTimeOffset.UnixEpoch.AddDays(7), [Shot("a", 1, 390, "light", "a-new.jpg")]);

        Assert.Equal(["bbb", "aaa", "ccc"], merged.Shots.Select(s => s.Commit));

        var again = HelpManifestWriter.Merge(merged, "2026-W47", "ddd", DateTimeOffset.UnixEpoch.AddDays(14), [Shot("b", 1, 390, "light", "b-new.jpg")]);

        Assert.Equal(["bbb", "ddd", "ccc"], again.Shots.Select(s => s.Commit));
        Assert.Equal("ddd", again.Commit);
    }

    [Fact]
    public void TheManifestTheWriterWrites_IsTheOneThePageReads()
    {
        var dir = Directory.CreateTempSubdirectory("help-manifest").FullName;
        try
        {
            var manifest = new HelpShotManifest("2026-W46", "abc123", DateTimeOffset.UnixEpoch, [Shot("create-series", 2, 1440, "dark", "create-series/2-1440-dark.jpg")]);

            HelpManifestWriter.Write(dir, manifest);
            var read = HelpManifestWriter.Read(dir);

            Assert.NotNull(read);
            Assert.Equal("abc123", read.Commit);
            var shot = Assert.Single(read.Shots);
            Assert.Equal("create-series", shot.Slug);
            Assert.Equal(new HelpShotMarker(10, 20, 30, 40), shot.Marker);
            Assert.Contains("\"imageWidth\"", File.ReadAllText(Path.Combine(dir, HelpManifestWriter.FileName)), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static HelpShot Shot(string slug, int step, int width, string theme, string file) =>
        new(slug, step, width, theme, file, 780, 780, new HelpShotMarker(10, 20, 30, 40));
}
