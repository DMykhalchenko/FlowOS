// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

/// <summary>
/// One of the two shapes a take is recorded in (#11802): a phone screen for a reel and a desktop one for a guide. The scale is set on the BROWSER (<c>--force-device-scale-factor</c>), because Chromium hands screencast
/// frames over in CSS pixels whatever a context's <c>DeviceScaleFactor</c> says (#11634) — so every frame must come out exactly viewport times scale, and <see cref="ClipFrameSize"/> fails the run when one does not.
/// </summary>
public sealed record ClipFormat(string Name, int Width, int Height, double Scale)
{
    public static readonly ClipFormat Reel = new("reel", 390, 844, 3);
    public static readonly ClipFormat Guide = new("guide", 1280, 720, 1.5);

    public bool IsPhone => Width < 768;

    public int FrameWidth => (int)Math.Round(Width * Scale, MidpointRounding.AwayFromZero);

    public int FrameHeight => (int)Math.Round(Height * Scale, MidpointRounding.AwayFromZero);

    public string ScaleFlag => $"--force-device-scale-factor={Scale.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}";

    public static ClipFormat Parse(string name) => name.Trim().ToLowerInvariant() switch
    {
        "reel" => Reel,
        "guide" => Guide,
        _ => throw new FormatException($"clip.bad_format: '{name}' (reel | guide)"),
    };
}
