using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Security;

/// <summary>
/// Guards #3082: an HTTP request must not carry an operand of the guard it is checked against.
///
/// <para>
/// <c>Booking.Cancel</c> computes its whole decision from two values — <c>classStartUtc - cancellationWindow</c>
/// — and <c>DELETE /bookings/{id}</c> accepted both of them in the request body. That is not a weakly
/// enforced gate; it is the absence of one wearing a gate's clothes: send a class start far enough ahead,
/// or a large enough window, and the check cannot fail. Any authenticated caller could cancel any booking
/// at any time, whatever the studio's late-cancellation policy said.
/// </para>
///
/// <para>
/// THE RULE: <b>the caller may bring the request, never the rule.</b> A class start is a FACT OF THE SLOT —
/// the system knows it and resolves it. A cancellation window is a STUDIO POLICY. Neither is the caller's
/// to give, and a value the caller must not be trusted with is best not accepted at all: a validated field
/// still has to be got right at every call site, while an absent one cannot be got wrong.
/// </para>
///
/// <para>
/// Why a test and not a code review: the rule had ALREADY been written down, one file away, when the
/// retired <c>/admin/bookings</c> form was fixed for the same defect (#2536). Its comment says it exactly —
/// <i>"supplying both sides of an invariant to the person it constrains is not a gate"</i> — and the HTTP
/// endpoint beside it kept doing precisely that for months. A rule that lives in a comment protects the
/// file the comment is in. This is the same shape as <c>IsBookableAt</c>, whose comment claimed "every
/// booking entry point asks it" while three of seven did (#3067), and as the <c>ActiveFacetRoles</c> gate
/// above: what gets re-derived by hand gets derived wrong.
/// </para>
///
/// <para>
/// Honest limit, so nobody reads more into a green run: this matches by NAME. It catches the observed
/// failure mode — a shape copied to a second endpoint, or restored by someone who did not read #3082 —
/// and it cannot catch the same value smuggled under a different name. The list is meant to GROW as
/// caller-supplied gate operands are identified elsewhere; a neighbouring instance is already known
/// (<c>MembershipEndpoints</c> takes <c>ValidFrom</c>/<c>ValidUntil</c> straight from the body, where the
/// domain reads them as calendar days) and is tracked separately rather than silently folded in here.
/// </para>
/// </summary>
public sealed class CallerSuppliedGateOperandGuardTests
{
    // Property name → the guard it is an operand of, i.e. why a caller must not supply it.
    private static readonly Dictionary<string, string> ForbiddenOnRequests = new(StringComparer.Ordinal)
    {
        ["ClassStartUtc"] = "Booking.Cancel computes its deadline as classStartUtc - cancellationWindow; the class start is a fact of the slot and must be resolved server-side (see IBookingAdminClient.CancelBookingWithReasonAsync / SlotStartLookup).",
        ["CancellationWindow"] = "Booking.Cancel's deadline operand; the cancellation window is studio policy, not a request field.",
    };

    [Fact]
    public void NoHttpRequestRecordCarriesTheOperandOfItsOwnGate()
    {
        var webRoot = RepoPath("src", "Web");
        Assert.True(Directory.Exists(webRoot), $"expected the Web project at {webRoot}");

        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(webRoot, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            foreach (var declaration in RequestRecordDeclaration.Matches(File.ReadAllText(file)).Cast<Match>())
            {
                var name = declaration.Groups["name"].Value;
                var parameters = declaration.Groups["parameters"].Value;

                foreach (var (property, why) in ForbiddenOnRequests)
                {
                    if (!Regex.IsMatch(parameters, $@"\b{Regex.Escape(property)}\b"))
                        continue;

                    offenders.Add(
                        $"{Path.GetRelativePath(RepoPath(), file)}: {name} accepts '{property}' from the caller. {why}");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            "An HTTP request must not carry an operand of the guard it is checked against (#3082). " +
            "Resolve the value server-side instead of accepting it:\n  " + string.Join("\n  ", offenders));
    }

    // A record whose name ends in `Request` — the repo's convention for an endpoint's request body.
    private static readonly Regex RequestRecordDeclaration = new(
        @"record\s+(?<name>\w*Request)\s*\((?<parameters>[^)]*)\)",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static string RepoPath(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        return parts.Length == 0 ? dir!.FullName : Path.Combine(new[] { dir!.FullName }.Concat(parts).ToArray());
    }
}
