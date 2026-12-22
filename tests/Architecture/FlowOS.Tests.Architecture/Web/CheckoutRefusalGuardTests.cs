namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for #3408, made twice on the same call (#3637). Opening a LiqPay checkout is the one Web action
/// that depends on a THIRD PARTY's configuration, so <c>IEventDetailClient.InitiateBookingPaymentAsync</c>
/// refuses — with <see cref="InvalidOperationException"/> — for reasons no gate on this side can predict:
/// a credential that predates the public-key split, an order settled out of band, a reference another tab
/// opened first. Uncaught, that does not show an error: it takes the Blazor circuit down. On a page's LOAD
/// path it is worse still, because the surface then cannot render at all for the very students it exists
/// for — a studio with one bad credential loses its booking page for everyone holding an unpaid booking.
///
/// The guard ENUMERATES the call sites rather than naming the two it knows about. A guard that asserts
/// "EventDetail.razor catches it" stays green when a third surface adds an unguarded call — which is
/// exactly how this recurred — so a new call site is a failure here until it is guarded, and a run that
/// discovers NO call sites fails too: an empty guard reads as protection while proving nothing.
/// </summary>
public sealed class CheckoutRefusalGuardTests
{
    private const string ThrowingCall = "InitiateBookingPaymentAsync";

    // The client is where the exception comes FROM (it is the caller's job to catch), so it is not a site.
    private static readonly string Implementation =
        Path.Combine("src", "Web", "FlowOS.Web", "Scheduling", "EventDetailClient.cs");

    // The interface declares the method in Contracts since net11 1.7; a declaration is not a call.
    private static readonly string Declaration =
        Path.Combine("src", "Web", "FlowOS.Web.Contracts", "Scheduling", "IEventDetailClient.cs");

    [Fact]
    public void EveryCallerOfTheCheckoutCall_CatchesItsRefusal()
    {
        var sites = CallSites();

        // Non-vacuity: this suite is evidence only if it found the surface it claims to cover. Zero call
        // sites means the method was renamed or moved, not that every caller is safe.
        Assert.True(sites.Count >= 2,
            $"Expected at least the two known {ThrowingCall} call sites (EventDetail.razor, BookingPage.razor); " +
            $"found {sites.Count}. If the method was renamed, rename it here too — do not delete the guard.");

        var unguarded = sites.Where(s => !CatchesInvalidOperation(s.Text, s.Line)).ToList();

        Assert.True(unguarded.Count == 0,
            "A checkout refusal must arrive as a notice, never as an uncaught exception (#3408). Unguarded " +
            $"call sites: {string.Join(", ", unguarded.Select(s => $"{s.File}:{s.Line}"))}");
    }

    private static List<(string File, int Line, string[] Text)> CallSites()
    {
        var root = FindRepoRoot();
        var webRoot = Path.Combine(root, "src", "Web");
        var sites = new List<(string, int, string[])>();

        foreach (var path in WebSources.Enumerate(webRoot, "*.*", SearchOption.AllDirectories)
                     .Where(p => p.EndsWith(".razor", StringComparison.Ordinal) || p.EndsWith(".cs", StringComparison.Ordinal))
                     .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                     .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            if (Path.GetRelativePath(root, path).Replace('\\', '/') is var rel && (rel == Implementation.Replace('\\', '/') || rel == Declaration.Replace('\\', '/')))
                continue;

            var lines = File.ReadAllLines(path);
            for (var i = 0; i < lines.Length; i++)
            {
                // #6336 — a comment NAMING the call is not a call, and SelfServiceBookingCheckout's header
                // comment (which explains that it reuses this call) was reported as an unguarded site.
                if (lines[i].Contains(ThrowingCall, StringComparison.Ordinal)
                    && !lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal))
                    sites.Add((Path.GetRelativePath(root, path).Replace('\\', '/'), i + 1, lines));
            }
        }

        return sites;
    }

    /// <summary>
    /// Walks upward from the call for an enclosing <c>try</c>, then forward from it for the matching
    /// <c>catch (InvalidOperationException …)</c>. Brace-counting rather than a regex, so a try block that
    /// closes BEFORE the call cannot be mistaken for one that encloses it.
    /// </summary>
    private static bool CatchesInvalidOperation(string[] lines, int callLine)
    {
        var depth = 0;
        for (var i = callLine - 1; i >= 0; i--)
        {
            depth += lines[i].Count(c => c == '}') - lines[i].Count(c => c == '{');

            if (depth >= 0 || !lines[i].TrimStart().StartsWith("try", StringComparison.Ordinal))
                continue;

            for (var j = callLine; j < lines.Length; j++)
            {
                var text = lines[j];
                if (text.Contains("catch", StringComparison.Ordinal))
                    return text.Contains("InvalidOperationException", StringComparison.Ordinal);
            }

            return false;
        }

        return false;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
