namespace FlowOS.UI.E2E.Tests.Infrastructure.Help;

/// <summary>
/// The browser a clip is recorded in. Chromium hands screencast frames over in CSS pixels whatever a context's <c>DeviceScaleFactor</c> says, so a recording asked at twice the viewport came out with the page
/// in its top-left quarter and grey around it (#11634). The scale has to be set on the browser itself; the layout stays that of the viewport.
/// </summary>
public sealed class ClipBrowserFixture : PlaywrightFixture
{
    public const int Scale = 2;

    public ClipBrowserFixture()
        : base([$"--force-device-scale-factor={Scale}"], launchWebKit: false)
    {
    }
}
