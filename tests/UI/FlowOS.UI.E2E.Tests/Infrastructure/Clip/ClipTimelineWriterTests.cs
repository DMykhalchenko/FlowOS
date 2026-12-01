// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;

namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

public sealed class ClipTimelineWriterTests
{
    private static readonly ClipViewport Phone = new(390, 844, 3);

    private static ClipTimeline Sample(Func<ClipTimeline, ClipTimeline>? change = null)
    {
        var timeline = new ClipTimeline(
            "first-class-reel",
            Phone,
            12.34567,
            1.23456,
            new ClipDataState("host-first-day", "20261130101500"),
            "https://stand.example",
            "3bb03d1531e0",
            [new ClipFrame(0.0004, "frames/000001.jpg"), new ClipFrame(0.5, "frames/000002.jpg")],
            [new ClipStepSpan("open", 1.5, 4.25)],
            [
                new ClipEvent("click", "open", 2, ClipRect.FromBox(39, 84.4, 195, 42.2, Phone)),
                new ClipEvent("key", "open", 3, null),
            ]);
        return change is null ? timeline : change(timeline);
    }

    [Fact]
    public void Serialize_WritesTheShapeAConsumerReads()
    {
        using var json = JsonDocument.Parse(ClipTimelineWriter.Serialize(Sample()));
        var root = json.RootElement;

        Assert.Equal("first-class-reel", root.GetProperty("take").GetString());
        Assert.Equal(390, root.GetProperty("viewport").GetProperty("width").GetInt32());
        Assert.Equal(3, root.GetProperty("viewport").GetProperty("scale").GetDouble());
        Assert.Equal(12.346, root.GetProperty("duration").GetDouble());
        Assert.Equal(1.235, root.GetProperty("pageReady").GetDouble());
        Assert.Equal("host-first-day", root.GetProperty("dataState").GetProperty("name").GetString());
        Assert.Equal("20261130101500", root.GetProperty("dataState").GetProperty("generation").GetString());
        Assert.Equal("https://stand.example", root.GetProperty("stand").GetString());
        Assert.Equal("3bb03d1531e0", root.GetProperty("build").GetString());
        Assert.Equal("frames/000002.jpg", root.GetProperty("frames")[1].GetProperty("file").GetString());
        Assert.Equal(0, root.GetProperty("frames")[0].GetProperty("t").GetDouble());
        Assert.Equal(4.25, root.GetProperty("steps")[0].GetProperty("end").GetDouble());
    }

    [Fact]
    public void Serialize_WritesAnEventRectAsSharesOfTheViewportAndOmitsItWhenThereIsNone()
    {
        using var json = JsonDocument.Parse(ClipTimelineWriter.Serialize(Sample()));
        var events = json.RootElement.GetProperty("events");

        var rect = events[0].GetProperty("rect");
        Assert.Equal(0.1, rect.GetProperty("point").GetProperty("x").GetDouble(), 6);
        Assert.Equal(0.1, rect.GetProperty("point").GetProperty("y").GetDouble(), 6);
        Assert.Equal(0.5, rect.GetProperty("size").GetProperty("w").GetDouble(), 6);
        Assert.Equal(0.05, rect.GetProperty("size").GetProperty("h").GetDouble(), 6);
        Assert.False(events[1].TryGetProperty("rect", out _));
    }

    [Fact]
    public void FromBox_KeepsAnElementPartlyOffTheScreenInsideTheViewport()
    {
        var rect = ClipRect.FromBox(-20, 800, 500, 200, Phone);

        Assert.Equal(0, rect.Point.X);
        Assert.InRange(rect.Size.W, 0, 1);
        Assert.InRange(rect.Size.H, 0, 1);
    }

    [Fact]
    public void Serialize_RefusesAFrameDatedBeforeTheOneAheadOfIt() =>
        Assert.Contains("frame frames/000002.jpg", Assert.Throws<InvalidOperationException>(() =>
            ClipTimelineWriter.Serialize(Sample(t => t with { Frames = [new ClipFrame(1, "frames/000001.jpg"), new ClipFrame(0.5, "frames/000002.jpg")] }))).Message);

    [Fact]
    public void Serialize_RefusesAStepThatEndsBeforeItStarts() =>
        Assert.Contains("'open'", Assert.Throws<InvalidOperationException>(() =>
            ClipTimelineWriter.Serialize(Sample(t => t with { Steps = [new ClipStepSpan("open", 5, 4)] }))).Message);

    [Fact]
    public void Serialize_RefusesTwoStepsWithOneId() =>
        Assert.Contains("share an id", Assert.Throws<InvalidOperationException>(() =>
            ClipTimelineWriter.Serialize(Sample(t => t with { Steps = [new ClipStepSpan("a", 0, 1), new ClipStepSpan("a", 1, 2)] }))).Message);

    [Fact]
    public async Task WriteAsync_PutsTimelineJsonInTheTakeFolder()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"clip-timeline-{Guid.NewGuid():N}");
        try
        {
            var path = await ClipTimelineWriter.WriteAsync(dir, Sample());

            Assert.Equal(Path.Combine(dir, "timeline.json"), path);
            Assert.Contains("\"take\": \"first-class-reel\"", await File.ReadAllTextAsync(path));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
