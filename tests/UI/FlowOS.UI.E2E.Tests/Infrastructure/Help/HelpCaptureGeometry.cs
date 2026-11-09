using FlowOS.Web.Help;

namespace FlowOS.UI.E2E.Tests.Infrastructure.Help;

/// <summary>A rectangle in CSS pixels.</summary>
public readonly record struct Box(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;
}

/// <summary>
/// The arithmetic of a help picture (D52-H3): which part of the screen is photographed around the marked control, and where the control lies in the picture the run took. Both come from the SAME measurement of the
/// element in the SAME run — the number marker is never placed by hand, so a page that moved a control moves the marker with it, or fails to find the control at all.
/// </summary>
public static class HelpCaptureGeometry
{
    /// <summary>The picture is at most this many CSS pixels on a side (the boards show a 390-px screen at 300 px, a 390-px square of a 1440 screen likewise).</summary>
    public const int ClipSize = 390;

    /// <summary>The square around <paramref name="element"/>, centred on it, no larger than <see cref="ClipSize"/> or than the viewport, and kept inside the viewport.</summary>
    public static Box ClipAround(Box element, int viewportWidth, int viewportHeight)
    {
        var width = Math.Min(ClipSize, viewportWidth);
        var height = Math.Min(ClipSize, viewportHeight);
        var centreX = element.X + (element.Width / 2);
        var centreY = element.Y + (element.Height / 2);

        var x = Math.Clamp(Math.Round(centreX - (width / 2.0)), 0, viewportWidth - width);
        var y = Math.Clamp(Math.Round(centreY - (height / 2.0)), 0, viewportHeight - height);
        return new Box(x, y, width, height);
    }

    /// <summary>The control's rectangle in the pixels of the picture: relative to the clip, times the device scale factor, clamped to the picture.</summary>
    public static HelpShotMarker MarkerIn(Box element, Box clip, int scale)
    {
        var left = Math.Clamp(element.X - clip.X, 0, clip.Width);
        var top = Math.Clamp(element.Y - clip.Y, 0, clip.Height);
        var right = Math.Clamp(element.Right - clip.X, 0, clip.Width);
        var bottom = Math.Clamp(element.Bottom - clip.Y, 0, clip.Height);

        return new HelpShotMarker(
            (int)Math.Round(left * scale),
            (int)Math.Round(top * scale),
            (int)Math.Round((right - left) * scale),
            (int)Math.Round((bottom - top) * scale));
    }
}
