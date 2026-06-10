using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #813: the social sign-in SVGs (<c>.signin-google-icon</c> /
/// <c>.signin-facebook-icon</c>) declare only a viewBox, so without an explicit size in CSS they
/// stretch to fill the button (a giant provider logo). This test fails if the icon size constraint
/// is removed from the stylesheet.
/// </summary>
public sealed class SocialLoginIconSizeGuardTests
{
    private static readonly string AppCss =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "css", "app.css");

    [Theory]
    [InlineData("signin-google-icon")]
    [InlineData("signin-facebook-icon")]
    public void SocialLoginIcon_HasExplicitSizeConstraint(string iconClass)
    {
        var css = File.ReadAllText(AppCss);

        // Find every rule block whose selector list mentions the icon class, and require one to set
        // both width and height (otherwise the unsized SVG fills its flex container).
        var sized = Regex.Matches(css, @"\.signin-[a-z]+-icon[^{}]*\{([^}]*)\}", RegexOptions.IgnoreCase)
            .Cast<Match>()
            .Where(m => m.Value.Contains(iconClass, StringComparison.OrdinalIgnoreCase))
            .Any(m => m.Groups[1].Value.Contains("width", StringComparison.OrdinalIgnoreCase)
                   && m.Groups[1].Value.Contains("height", StringComparison.OrdinalIgnoreCase));

        Assert.True(
            sized,
            $".{iconClass} must declare an explicit width and height in app.css so the social-login " +
            "SVG cannot stretch to fill the button (#813).");
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
