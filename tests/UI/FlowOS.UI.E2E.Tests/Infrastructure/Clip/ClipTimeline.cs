// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

public sealed record ClipViewport(int Width, int Height, double Scale);

public sealed record ClipFrame(double T, string File);

public sealed record ClipStepSpan(string Id, double T, double End);

public sealed record ClipPoint(double X, double Y);

public sealed record ClipSize(double W, double H);

/// <summary>Where on the screen an event happened, as shares of the viewport (0 to 1): the top-left <see cref="Point"/> and the <see cref="Size"/> of the element.</summary>
public sealed record ClipRect(ClipPoint Point, ClipSize Size)
{
    public static ClipRect FromBox(double x, double y, double width, double height, ClipViewport viewport)
    {
        static double Share(double value, double whole) => Math.Round(Math.Clamp(value / whole, 0, 1), 4);
        return new(new ClipPoint(Share(x, viewport.Width), Share(y, viewport.Height)), new ClipSize(Share(width, viewport.Width), Share(height, viewport.Height)));
    }
}

/// <summary>An action on the page. <see cref="Rect"/> is there when the action had an element (a click, a fill, a scroll into view) and absent otherwise (a key, a pause, a goto, a scroll by pixels).</summary>
public sealed record ClipEvent(string Kind, string Step, double T, ClipRect? Rect);

public sealed record ClipDataState(string Name, string Generation);

/// <summary>What a consumer reads to assemble clips without recording again. Times are seconds on the take's own clock, which starts when the recording starts.</summary>
public sealed record ClipTimeline(
    string Take,
    ClipViewport Viewport,
    double Duration,
    double PageReady,
    ClipDataState DataState,
    string Stand,
    string Build,
    IReadOnlyList<ClipFrame> Frames,
    IReadOnlyList<ClipStepSpan> Steps,
    IReadOnlyList<ClipEvent> Events);
