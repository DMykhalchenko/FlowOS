using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace FlowOS.UI.E2E.Tests.Infrastructure;

public static class VisualRegressionHelper
{
    /// <summary>Fraction of total pixels allowed to differ before the test fails.</summary>
    private const double PixelThreshold = 0.02;

    private static readonly bool UpdateSnapshots =
        string.Equals(Environment.GetEnvironmentVariable("FLOWOS_E2E_UPDATE_SNAPSHOTS"), "1", StringComparison.Ordinal);

    private static string BaselinesDir =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "baselines"));

    public static async Task AssertMatchesBaselineAsync(
        IPage page, string name, BrowserProfile profile, Theme theme)
    {
        var fileName = $"{name}-{profile}-{theme}.png".ToLowerInvariant();
        var baselinePath = Path.Combine(BaselinesDir, fileName);
        var screenshot = await page.ScreenshotAsync(new() { FullPage = false, Animations = ScreenshotAnimations.Disabled });

        if (UpdateSnapshots)
        {
            Directory.CreateDirectory(BaselinesDir);
            await File.WriteAllBytesAsync(baselinePath, screenshot);
            return;
        }

        // A missing baseline used to be written and reported as a PASS. With zero baselines
        // committed, that made every visual test green without ever comparing a pixel (#3390).
        // Capturing a baseline is an explicit act: FLOWOS_E2E_UPDATE_SNAPSHOTS=1.
        Assert.SkipUnless(
            File.Exists(baselinePath),
            $"No baseline for {fileName} — nothing to compare against. " +
            "Capture one with FLOWOS_E2E_UPDATE_SNAPSHOTS=1 dotnet test --filter Category=RequiresE2E.");

        var baselineBytes = await File.ReadAllBytesAsync(baselinePath);
        var (diffRatio, diffPath) = ComputePixelDiff(baselineBytes, screenshot, baselinePath);

        Assert.True(
            diffRatio <= PixelThreshold,
            $"Visual regression: {fileName} has {diffRatio:P1} changed pixels " +
            $"(threshold {PixelThreshold:P0}). " +
            (diffPath is not null ? $"Diff image: {diffPath}. " : string.Empty) +
            "Run FLOWOS_E2E_UPDATE_SNAPSHOTS=1 dotnet test to refresh baselines.");
    }

    private static (double DiffRatio, string? DiffPath) ComputePixelDiff(
        byte[] baselineBytes, byte[] actualBytes, string baselinePath)
    {
        using var baseline = Image.Load<Rgba32>(baselineBytes);
        using var actual = Image.Load<Rgba32>(actualBytes);

        // Dimension mismatch → treat as 100% regression; write actual as the diff artifact.
        if (baseline.Width != actual.Width || baseline.Height != actual.Height)
        {
            using var actualImg = Image.Load<Rgba32>(actualBytes);
            return (1.0, WriteDiff(actualImg, baselinePath));
        }

        var totalPixels = baseline.Width * baseline.Height;
        var diffCount = 0;
        using var diffImage = new Image<Rgba32>(baseline.Width, baseline.Height);

        for (var y = 0; y < baseline.Height; y++)
        {
            for (var x = 0; x < baseline.Width; x++)
            {
                var b = baseline[x, y];
                var a = actual[x, y];

                if (b != a)
                {
                    diffCount++;
                    diffImage[x, y] = Color.Red;
                }
                else
                {
                    // Dim matching pixels so differing ones stand out.
                    diffImage[x, y] = new Rgba32((byte)(b.R / 4), (byte)(b.G / 4), (byte)(b.B / 4), 255);
                }
            }
        }

        var ratio = diffCount / (double)totalPixels;
        if (ratio > PixelThreshold)
        {
            return (ratio, WriteDiff(diffImage, baselinePath));
        }

        return (ratio, null);
    }

    private static string WriteDiff(Image<Rgba32> diffImage, string baselinePath)
    {
        var diffDir = Path.Combine(Path.GetDirectoryName(baselinePath)!, "diffs");
        Directory.CreateDirectory(diffDir);
        var diffPath = Path.Combine(diffDir, Path.GetFileName(baselinePath));
        diffImage.SaveAsPng(diffPath);
        return diffPath;
    }
}
