using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// Guard for #1865 gaps 1 & 4 (component-canon §6): FlowCard sizing obeys the tuning-fork law — the
// accent graphic (--accent) sets the row height and every derived size is calc()-from --accent, never
// a per-breakpoint pixel absolute; and the «зараз» focus row boosts its avatar aura distinctly.
public sealed class FlowCardSizingGuardTests
{
    private static readonly string Css = File.ReadAllText(
        Path.Combine(FindRepoRoot(), "src/Web/FlowOS.Web/Components/Shared/FlowCard.razor.css"));

    [Fact]
    public void Avatar_Size_DerivesFromAccent()
    {
        Assert.Contains("width: var(--accent)", Css);
        Assert.Contains("height: var(--accent)", Css);
    }

    [Fact]
    public void RowHeight_DerivesFromAccent_NotAbsolutes()
    {
        Assert.Contains("min-height: calc(var(--accent)", Css);

        // No fixed row-height or avatar-size absolutes may survive (the tuning-fork forbids
        // per-breakpoint pixel sizing). The old leaks were min-height:72px/80px and 48px avatars.
        Assert.DoesNotMatch(new Regex(@"min-height:\s*\d+px"), Css);
        Assert.DoesNotMatch(new Regex(@"(width|height):\s*48px"), Css);
    }

    [Fact]
    public void ResponsiveBreakpoint_TunesTheAccentKnob_NotHeightDirectly()
    {
        // The 640px breakpoint must adjust --accent (one knob), not set a raw min-height.
        var media = Css[Css.IndexOf("min-width: 640px", StringComparison.Ordinal)..];
        Assert.Contains("--accent:", media[..Math.Min(260, media.Length)]);
    }

    [Fact]
    public void FocusRow_BoostsAvatarAura()
    {
        Assert.Contains(".fc-focus .fc-av", Css);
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
