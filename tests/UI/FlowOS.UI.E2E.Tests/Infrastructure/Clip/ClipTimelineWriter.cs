// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

/// <summary>Writes <c>timeline.json</c> of a take, camelCase and indented, times rounded to the millisecond. It refuses a timeline that contradicts itself rather than hand a consumer one.</summary>
public static class ClipTimelineWriter
{
    public const string FileName = "timeline.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize(ClipTimeline timeline)
    {
        Check(timeline);
        return JsonSerializer.Serialize(Round(timeline), Options);
    }

    public static async Task<string> WriteAsync(string takeDirectory, ClipTimeline timeline)
    {
        var json = Serialize(timeline);
        Directory.CreateDirectory(takeDirectory);
        var path = Path.Combine(takeDirectory, FileName);
        await File.WriteAllTextAsync(path, json);
        return path;
    }

    private static void Check(ClipTimeline timeline)
    {
        for (var i = 1; i < timeline.Frames.Count; i++)
        {
            if (timeline.Frames[i].T < timeline.Frames[i - 1].T)
                throw new InvalidOperationException($"clip.timeline: frame {timeline.Frames[i].File} is dated before the frame ahead of it");
        }

        foreach (var step in timeline.Steps)
        {
            if (step.End < step.T)
                throw new InvalidOperationException($"clip.timeline: step '{step.Id}' ends before it starts");
        }

        if (timeline.Steps.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count() != timeline.Steps.Count)
            throw new InvalidOperationException("clip.timeline: two steps share an id");

        if (timeline.Frames.Count != 0 && timeline.Duration < timeline.Frames[^1].T)
            throw new InvalidOperationException("clip.timeline: a frame arrived after the end of the take");
    }

    private static double Ms(double seconds) => Math.Round(seconds, 3);

    private static ClipTimeline Round(ClipTimeline t) => t with
    {
        Duration = Ms(t.Duration),
        PageReady = Ms(t.PageReady),
        Frames = [.. t.Frames.Select(f => f with { T = Ms(f.T) })],
        Steps = [.. t.Steps.Select(s => s with { T = Ms(s.T), End = Ms(s.End) })],
        Events = [.. t.Events.Select(e => e with { T = Ms(e.T) })],
    };
}
