using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture;

// #2559 — a handler registered in DI that nobody resolves is a feature nobody can use.
//
// Nineteen of them exist today. Each has exactly TWO references in the whole repository: its own
// definition, and its AddScoped<T>() line. No endpoint, no page, no caller. The code compiles, it is
// wired, and no user will ever reach it:
//
//   · the waitlist NEVER PROMOTES ANYONE      (PromoteFromWaitlistHandler)
//   · LearningPaths is unreachable ENTIRELY   (enrol · withdraw · mark-step · progress · list · read)
//   · a follower CANNOT BE BLOCKED            (Block/UnblockFollowerHandler)
//
// This is the third instance of one shape in a single day, alongside a query that had never once executed
// against a database (#2519) and a dock key offered for a transition the domain refuses (#2520). The shape:
// THE CODE IS THERE, IT BUILDS, IT IS REGISTERED — AND IT IS UNREACHABLE. Neither a test nor a screenshot
// can see it, because there is no button. It is visible only to the question "who calls this?".
//
// And no class diagram can show it either: a diagram draws what exists, never what is reached. That is
// precisely why this is a guard and not a review checklist.
//
// The nineteen are allowlisted BELOW, each pointing at the issue that will resolve it — so this guard stops
// a TWENTIETH while the existing ones stay visible instead of hidden. Deleting a name from the list without
// wiring or removing the handler is how the defect comes back.
public sealed class OrphanedHandlerGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly Regex Registration = new(@"AddScoped<([A-Za-z0-9_]*Handler)>\(\)", RegexOptions.Compiled);

    // Known-unreachable, tracked in #2559. Each must be WIRED or DELETED — an unreachable handler is not
    // neutral: it is still built, tested, migrated and kept honest, in exchange for nothing.
    private static readonly HashSet<string> KnownOrphans =
    [
        "AddEventParticipantToClientBaseHandler",
        "BlockFollowerHandler",
        "EnrolStudentHandler",
        "EstablishTeacherEdgeHandler",
        "GetCollaborationHandler",
        "GetEnrollmentProgressQueryHandler",
        "GetPaymentProviderConnectionQueryHandler",
        "GetPublishedLearningPathQueryHandler",
        "GetStudentEnrollmentsQueryHandler",
        "GetStudentsForTeacherHandler",
        "MarkStepCompleteHandler",
        // PromoteFromWaitlistHandler is WIRED (#2559): BookingCancelled now says which seat freed up,
        // and WaitlistPromotionOnCancellationHandler answers it. The list shrinks with the fix, which
        // is the only thing that keeps it from rotting into a place where names go to be forgotten.
        "RevokeRelationshipChannelHandler",
        // Messenger module foundation (#3706) — domain+application scaffold only, deliberately
        // scoped to stop short of UI/OAuth wiring (owner decision, see #3680's decomposition).
        // Each is wired by a specific tracked issue, not left open-ended:
        //   CreateActiveMessengerIdentityBindingHandler
        //     — orphaned again by #3854: its sole caller, CompleteMessengerPersonConnectHandler, was
        //     removed because the OAuth flow it drove could never produce a real Send-API PSID (Meta
        //     requires the person to message the Page first — see
        //     docs/architecture/messenger-identity-binding.md). The domain operation itself is still
        //     correct; the follow-up Feature issue's inbound-webhook handler is its intended next caller.
        //   RevokeMessengerIdentityBindingHandler
        //     — still WIRED: MessengerConnectClient.DisconnectAsync calls it directly.
        //   ConnectMessengerPageHandler, DisconnectMessengerPageHandler
        //     — WIRED (#3709): CompleteMessengerPageConnectHandler/MessengerAdminClient now call them,
        //     so they come off this list.
        //   MarkMessengerPageDegradedHandler, MarkMessengerPageHealthyHandler
        //     — still orphaned; #3707's adapter is their intended caller (it decides a connection is
        //     degraded or healthy from what Meta answers). #3710's dispatcher does NOT call them.
        "CreateActiveMessengerIdentityBindingHandler",
        "MarkMessengerPageDegradedHandler",
        "MarkMessengerPageHealthyHandler",
        // RevokeTelegramBindingHandler is WIRED (#2570): «Відключити» in notification settings reaches it.
        // A person could not disconnect their own Telegram from inside the product until this — which is a
        // privacy control, not a convenience. Two names off this list now; that is the point of the list.
        "SetSlugHandler",
        "SeverTeacherEdgeHandler",
        "SuspendPractitionerProfileHandler",
        "UnblockFollowerHandler",
        "WithdrawEnrollmentHandler",
    ];

    [Fact]
    public void NoNewHandlerIsRegisteredWithoutACaller()
    {
        var src = Path.Combine(RepoRoot, "src");
        var sources = Directory
            .EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
                        && !f.Contains("/obj/", StringComparison.Ordinal)
                        && !f.Contains("/bin/", StringComparison.Ordinal))
            .ToList();

        var text = sources.ToDictionary(f => f, File.ReadAllText);

        var registered = text.Values
            .SelectMany(t => Registration.Matches(t).Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);

        var orphans = new List<string>();

        foreach (var handler in registered)
        {
            // A caller is a file that names the handler and is NEITHER its own definition file NOR a DI
            // wiring file. The definition lives beside the command it handles (CreateFooCommand.cs holds
            // CreateFooHandler), so match by the command's name rather than by the file name alone.
            var stem = handler.EndsWith("QueryHandler", StringComparison.Ordinal)
                ? handler[..^"QueryHandler".Length]
                : handler[..^"Handler".Length];

            var hasCaller = text.Any(kv =>
                kv.Value.Contains(handler, StringComparison.Ordinal)
                && !kv.Key.EndsWith("InfrastructureExtensions.cs", StringComparison.Ordinal)
                && !Path.GetFileName(kv.Key).StartsWith(stem, StringComparison.Ordinal));

            if (!hasCaller)
                orphans.Add(handler);
        }

        var appeared = orphans.Where(o => !KnownOrphans.Contains(o)).OrderBy(o => o, StringComparer.Ordinal).ToList();
        var resolved = KnownOrphans.Where(k => !orphans.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();

        Assert.True(
            appeared.Count == 0,
            "A handler is registered in DI and resolved by NOBODY — it is a feature no user can reach, and "
            + "neither a test nor a screenshot can see that, because there is no button (#2559). Wire it to a "
            + "caller, or delete it.\n  " + string.Join("\n  ", appeared));

        // Wiring one is a win, and the list must shrink with it — otherwise the allowlist rots into a place
        // where names go to be forgotten, which is the failure mode of every allowlist ever written.
        Assert.True(
            resolved.Count == 0,
            "These handlers now HAVE callers — remove them from KnownOrphans so the list keeps meaning what it "
            + "says (#2559):\n  " + string.Join("\n  ", resolved));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
