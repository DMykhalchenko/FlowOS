using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #3002 — the inline-style half, and why it is a ledger rather than a gate.
///
/// The issue's premise was that CSP strips render-time inline styles. It does on the Mini App
/// (<c>style-src 'self'</c>) and does NOT on the main surface, which sends
/// <c>style-src 'self' 'unsafe-inline'</c> on purpose — <c>SecurityHeadersMiddleware</c> states why:
/// *required because RadzenDataGrid renders inline style attributes for column widths and virtual scroll
/// positioning. Remove when RadzenDataGrid is replaced with a native table component.*
///
/// Two things follow, and they pull in opposite directions:
///
/// <list type="bullet">
/// <item>Failing on inline styles today would contradict a deliberate, documented decision — a guard that
/// argues with an intentional carve-out gets switched off, and takes its useful half with it.</item>
/// <item>The debt is real. The styles are invisible to the author-time #602 hook, because that hook looks
/// for a literal <c>style=</c> in a <c>.razor</c> and these are composed in C# — a live example is
/// PractitionerPublicProfilePage building its aura by interpolation. They work only while the carve-out
/// stands.</item>
/// </list>
///
/// So the test below watches the CONDITION rather than the symptom. The day <c>'unsafe-inline'</c> leaves
/// the policy, this fails and names every inline style the component suite renders — which is exactly when
/// someone needs that list, and exactly when nobody would think to go looking for it.
/// </summary>
public sealed class InlineStyleLedgerTests
{
    private static readonly string Middleware = Path.Combine(
        RepoRoot(), "src", "Web", "FlowOS.Web", "Middleware", "SecurityHeadersMiddleware.cs");

    [Fact]
    public void WhenTheUnsafeInlineCarveOutGoes_EveryRenderedInlineStyleBecomesADefect()
    {
        var policy = File.ReadAllText(Middleware);
        var carveOutStands = policy.Contains("style-src 'self' 'unsafe-inline'", StringComparison.Ordinal);

        if (carveOutStands)
            return; // the ledger is debt, not a failure — see the class remarks

        Assert.True(ScopedCssRenderGuard.InlineStyles.Count == 0,
            "`'unsafe-inline'` is gone from style-src, so CSP now STRIPS these, and each one renders " +
            "unstyled in production while looking correct everywhere else (#602). They are composed in C# " +
            "rather than written as a literal `style=`, which is why the author-time hook never saw them. " +
            "Move each into a scoped .razor.css rule:" + Environment.NewLine +
            string.Join(Environment.NewLine, ScopedCssRenderGuard.InlineStyles));
    }

    /// <summary>
    /// The ledger is only meaningful if the suite actually rendered something first. Asserting on an empty
    /// ledger because nothing ran would be the same silent pass this whole issue exists to prevent.
    /// </summary>
    [Fact]
    public void TheGuardActuallyInspectedMarkup_SoAnEmptyLedgerWouldMeanSomething()
    {
        new LedgerProbe().RenderSomething();
        Assert.NotEmpty(ScopedCssRenderGuard.KnownComponents);
    }

    private sealed class LedgerProbe : FlowOSTestContext
    {
        internal void RenderSomething() => Render<FlowOS.Web.Components.Shared.FlowIcon>(
            p => p.Add(c => c.Name, "feed"));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
