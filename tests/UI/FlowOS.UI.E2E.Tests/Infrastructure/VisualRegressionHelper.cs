namespace FlowOS.UI.E2E.Tests.Infrastructure;

public static class VisualRegressionHelper
{
    private static readonly bool UpdateSnapshots =
        string.Equals(Environment.GetEnvironmentVariable("FLOWOS_E2E_UPDATE_SNAPSHOTS"), "1", StringComparison.Ordinal);

    private static string BaselinesDir =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "baselines"));

    public static async Task AssertMatchesBaselineAsync(IPage page, string name, BrowserProfile profile, Theme theme)
    {
        var fileName = $"{name}-{profile}-{theme}.png".ToLowerInvariant();
        var baselinePath = Path.Combine(BaselinesDir, fileName);
        var screenshot = await page.ScreenshotAsync(new() { FullPage = false });

        if (UpdateSnapshots || !File.Exists(baselinePath))
        {
            Directory.CreateDirectory(BaselinesDir);
            await File.WriteAllBytesAsync(baselinePath, screenshot);
            return;
        }

        var baseline = await File.ReadAllBytesAsync(baselinePath);
        // Size-based heuristic: > 5% difference signals a render change worth investigating.
        var sizeDiff = Math.Abs(screenshot.Length - baseline.Length) / (double)Math.Max(baseline.Length, 1);
        Assert.True(sizeDiff < 0.05,
            $"Visual regression: {fileName} differs from baseline by {sizeDiff:P0} " +
            $"(run FLOWOS_E2E_UPDATE_SNAPSHOTS=1 dotnet test to refresh)");
    }
}
