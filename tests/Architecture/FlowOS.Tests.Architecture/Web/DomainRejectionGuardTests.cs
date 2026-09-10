using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// A domain rejection nobody named must not kill the page (#2708).
///
/// `InvalidOperationException` with a dot-namespaced key is the SANCTIONED way for a module to say no
/// (AGENTS.md). A Web surface catches the codes its author thought of, one `when (ex.Message == …)` arm at
/// a time — and every invariant the domain adds LATER escapes those arms. On an HTTP path that is safe:
/// `DomainProblemDetailsMiddleware` is a global net. A Blazor circuit never reaches it, so the same throw
/// hits the `<ErrorBoundary>` and takes the page down.
///
/// So the rule is not "catch every code" — nobody can, and the list would rot anyway. The rule is: IF a
/// surface filters on SPECIFIC codes, it must ALSO have an arm that catches EVERY domain code —
/// `when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))`, or a blunt unfiltered catch. Then
/// reachability stops mattering, which is the only way this survives the domain growing.
///
/// Two live instances in one evening prove it is not theoretical: #2648 (an invalid phone number killed
/// /admin/settings — and the localizer already HAD a translated sentence for it) and #2705 (a follow-click
/// tore down the circuit on an outbox serialization throw).
///
/// KNOWN LIMIT, stated rather than hidden: this checks a FILE, not a method. A file whose method A has the
/// general net while method B leaks would pass. It is a first net, not a proof — it catches the shape that
/// actually bit us twice, and it fails loudly on the next surface that adds a filtered chain with no
/// fallback. A method-level check needs a real parser (Roslyn), and is worth doing if this ever passes
/// while a circuit still dies.
/// </summary>
public sealed class DomainRejectionGuardTests
{
    // A filtered arm: `catch (InvalidOperationException ex) when (...)`.
    private static readonly Regex Filtered = new(
        @"catch\s*\(\s*InvalidOperationException[^)]*\)\s*when", RegexOptions.Compiled);

    // A CATCH-EVERY-DOMAIN-CODE arm — the thing that actually closes the hole. Two accepted forms:
    //
    //   catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
    //   catch (InvalidOperationException)                        // unfiltered
    //
    // The first is the BETTER one, and it is what `DomainAction` and the middleware both use: it catches
    // every rejection the domain can make — named or not, today's or next month's — while letting a
    // NullReference or a broken connection bubble. Those are bugs, not refusals, and dressing a bug up as
    // "the domain said no" hides it. The unfiltered form also closes the hole, more bluntly, so it passes.
    private static readonly Regex GeneralNet = new(
        @"catch\s*\(\s*InvalidOperationException(\s+\w+)?\s*\)\s*(?:when\s*\(\s*[\w.]*IsDomainErrorCode|(?!when)[\s\r\n]*\{)",
        RegexOptions.Compiled);

    // A catch-all (`catch (Exception)` / `catch {`) also closes the hole — a surface that swallows
    // everything cannot be killed by a domain code either. Rarer, and blunter, but not a violation.
    private static readonly Regex CatchAll = new(
        @"catch\s*(\(\s*Exception(\s+\w+)?\s*\)\s*(?!when))?[\s\r\n]*\{", RegexOptions.Compiled);

    // #2715 — A CALL THAT CHANGES SOMETHING.
    //
    // The first version of this guard only looked at files that ALREADY filtered on specific codes, and
    // asked whether they also generalised. That is the wrong question. A surface catching NOTHING was
    // invisible to it — and one was sitting in the very file #2708 edited: `StudioSettingsBody`'s
    // `SaveDisciplinesAsync` had no catch of any kind, and `SetProviderAsync` had a `try/finally` with no
    // `catch`, which is not protection at all: it resets a flag and lets the throw fly on.
    //
    // The real rule: a surface that MUTATES must have a net. Read-only surfaces need none — a query does
    // not refuse.
    // `base.SetParametersAsync` is Blazor's own lifecycle, not a mutation — excluded, or every component
    // that overrides it would be a false positive and the guard would be noise nobody reads.
    private static readonly Regex Mutation = new(
        @"\b(?!base\b)\w+\.\s*(?:Set|Create|Update|Delete|Save|Toggle|Cancel|Revoke|Grant|Mark|Open|Seal|Invite|"
        + @"Follow|Unfollow|Request|Promote|Join|Leave|Activate|Deactivate|Connect|Disconnect|Clear|Link|Unlink)\w*Async\(",
        RegexOptions.Compiled);

    // `DomainAction` IS the net — a surface that routes its mutation through it needs no catch of its own.
    private static readonly Regex UsesDomainAction = new(@"DomainAction\.TryAsync", RegexOptions.Compiled);

    // COMPONENTS WHOSE MUTATION CANNOT THROW, because the client they call already caught it.
    //
    // `PaymentProviderConnectionsClient` and `PrivacyRequestClient` catch every `InvalidOperationException`
    // and return a result carrying the code; both bodies map it to a sentence and render it. A `DomainAction`
    // net on top of that would catch a throw that cannot arrive — protection in name only, and the kind of
    // decoration this repository keeps having to delete.
    //
    // The promise lives in ANOTHER FILE, so it is verified, not trusted: each entry names the client, and
    // `ClientsThatSwallowRejections_StillSwallowThem` below fails the moment one of them stops swallowing —
    // which is the exact moment the exclusion turns into a hole.
    private static readonly Dictionary<string, string> RejectionCaughtInClient = new(StringComparer.Ordinal)
    {
        ["PaymentsSettingsBody.razor"] = Path.Combine("Payments", "PaymentProviderConnectionsClient.cs"),
        ["PrivacySettingsBody.razor"] = Path.Combine("Privacy", "PrivacyRequestClient.cs"),
        // #2863 — TenantNotificationDefaultsBody's one mutation (SetTenantDefaultsAsync) is caught in the
        // client, which maps any domain refusal to a NotificationsAdminResult the body renders as a message.
        ["TenantNotificationDefaultsBody.razor"] = Path.Combine("Notifications", "NotificationsAdminClient.cs"),
    };

    // #5566 — AN OUTBOX HANDLER IS NOT A SURFACE, and for it the general net would be the defect.
    //
    // Everything above is about a Blazor CIRCUIT: a rejection nobody named escapes the filtered arms, hits
    // the ErrorBoundary and takes the page down with it. An IOutboxEventHandler has no page and no circuit.
    // It runs in OutboxDrainer, which already catches per subscriber, records the error against the message
    // and retries it — so a code the handler did not name SHOULD escape and be recorded loudly. Adding
    // `when (IsDomainErrorCode(ex.Message))` there would swallow every future invariant into a silent
    // return, which is the failure this repository keeps finding under other names.
    //
    // Matched on the DECLARATION, not on a folder or a filename suffix: a file that stops implementing the
    // interface stops being excluded on the same commit.
    private static readonly Regex OutboxHandler = new(
        @":\s*(?:[\w.]+\s*,\s*)*IOutboxEventHandler\b", RegexOptions.Compiled);

    private static IEnumerable<string> WebSourceFiles()
    {
        var root = FindWebRoot();

        return Directory
            .EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
    }

    private static string FindWebRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Web", "FlowOS.Web");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate src/Web/FlowOS.Web from the test output directory.");
    }

    /// <summary>
    /// #5566 — the control for the outbox exclusion. An exclusion that matches nothing is not protection,
    /// it is a regex that quietly stopped working, and this guard would go on passing either way.
    /// </summary>
    [Fact]
    public void TheOutboxExclusion_MatchesARealHandlerThatFiltersDomainCodes()
    {
        var excluded = WebSourceFiles()
            .Where(f => Filtered.IsMatch(File.ReadAllText(f)) && OutboxHandler.IsMatch(File.ReadAllText(f)))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Contains("SeatReleaseOnPaymentAbandonmentHandler.cs", excluded);
    }

    [Fact]
    public void EverySurfaceThatFiltersDomainCodes_AlsoCatchesTheRest()
    {
        var offenders = new List<string>();
        var scanned = 0;

        foreach (var file in WebSourceFiles())
        {
            var text = File.ReadAllText(file);
            if (!Filtered.IsMatch(text)) continue;

            scanned++;

            // The two NETS themselves. Their filtered catch IS the net — `IsDomainErrorCode` is the filter,
            // and it is deliberate: a terminal catch here would swallow the non-domain exceptions the host
            // must still see (a NullReference is a bug, not a rejection, and must not be dressed as one).
            // `DomainProblemDetailsMiddleware` nets the HTTP path; `DomainAction` nets the circuit.
            if (file.EndsWith("DomainProblemDetailsMiddleware.cs", StringComparison.Ordinal)) continue;
            if (file.EndsWith("DomainAction.cs", StringComparison.Ordinal)) continue;

            // #5566 — see OutboxHandler: no circuit to protect, and an unnamed code must stay loud.
            if (OutboxHandler.IsMatch(text)) continue;

            if (!GeneralNet.IsMatch(text) && !CatchAll.IsMatch(text))
                offenders.Add(Path.GetFileName(file));
        }

        // The assertion that makes the assertion mean something: if the scan finds nothing to check, it is
        // not scanning (the lesson PlatformScopeInvariantTests had to learn — an empty set passes forever).
        Assert.True(scanned > 0, "Found NO Web surface filtering on domain error codes — the scan is not scanning.");

        Assert.True(offenders.Count == 0,
            "These Web surfaces catch SPECIFIC domain error codes but have no arm that catches the REST. "
            + "Any code they did not name — including every invariant the domain adds later — escapes and "
            + "kills the Blazor circuit (#2708, #2648, #2705). Add:\n\n"
            + "    catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))\n\n"
            + "(see FlowOS.Web.Errors.DomainAction — it is the circuit's twin of DomainProblemDetailsMiddleware):\n  - "
            + string.Join("\n  - ", offenders));
    }

    // #2715 — THE RULE THE FIRST VERSION SHOULD HAVE BEEN.
    //
    // A COMPONENT that mutates runs on a circuit, and a circuit has no middleware behind it. If the domain
    // refuses, the throw reaches the ErrorBoundary and the page is gone. So: mutate, and you must have a
    // net — `DomainAction`, or a catch of your own.
    //
    // Scoped to components deliberately. An HTTP endpoint is already covered by
    // DomainProblemDetailsMiddleware; a seeder is not a circuit and its failure is a startup crash, which
    // is a fine way for a seeder to fail.
    //
    // A COMPONENT IS A `.razor` (or its code-behind), not every file under Components/. A plain `.cs` there is
    // a service — a client, a state holder, a record — and a service is the WRONG place for this net: it would
    // have to swallow the rejection to satisfy the guard, and the component that must SHOW it would never see
    // it. Every other Web client already lives outside Components/ and is out of scope for that reason; the one
    // that sits inside it (`ActiveFacetClient`) does so by accident of layout, not because it is a circuit. Its
    // net is in `FlowAccountMenu`, the surface that calls it.
    [Fact]
    public void EveryComponentThatMutates_HasANet()
    {
        var offenders = new List<string>();
        var scanned = 0;

        foreach (var file in WebSourceFiles())
        {
            if (!file.Contains($"{Path.DirectorySeparatorChar}Components{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            if (!file.EndsWith(".razor", StringComparison.Ordinal)
                && !file.EndsWith(".razor.cs", StringComparison.Ordinal))
                continue;

            var text = File.ReadAllText(file);
            if (!Mutation.IsMatch(text)) continue;

            scanned++;

            if (RejectionCaughtInClient.ContainsKey(Path.GetFileName(file))) continue;
            if (UsesDomainAction.IsMatch(text)) continue;
            if (GeneralNet.IsMatch(text) || CatchAll.IsMatch(text)) continue;

            offenders.Add(Path.GetFileName(file));
        }

        Assert.True(scanned > 0, "Found NO mutating component — the scan is not scanning.");

        Assert.True(offenders.Count == 0,
            "These components CHANGE something and have no net. A circuit has no middleware behind it: when "
            + "the domain refuses, the throw reaches the <ErrorBoundary> and the page is gone (#2715, #2708, "
            + "#2648, #2705). Route the mutation through FlowOS.Web.Errors.DomainAction, or catch it:\n  - "
            + string.Join("\n  - ", offenders));
    }

    // THE EXCLUSION ABOVE, KEPT HONEST.
    //
    // Two bodies are excused from having a net because their client holds one. That is a claim about a file
    // they do not own, and an excuse nobody re-checks is how a guard ends up green over a hole. So re-check it:
    // the named client must still have a TERMINAL catch of `InvalidOperationException` (unfiltered — it is
    // catching the whole class, not a code it happened to name). Take that away and the component is naked
    // again, and this test says so before a person finds out by killing a page.
    [Fact]
    public void ClientsThatSwallowRejections_StillSwallowThem()
    {
        var root = FindWebRoot();

        foreach (var (component, clientPath) in RejectionCaughtInClient)
        {
            var file = Path.Combine(root, clientPath);
            Assert.True(File.Exists(file),
                $"{component} is excused from the mutation net because {clientPath} catches the rejection for "
                + "it — and that file is gone. Re-check the component: it may now be unprotected.");

            Assert.True(GeneralNet.IsMatch(File.ReadAllText(file)),
                $"{clientPath} no longer catches every InvalidOperationException, so the domain's refusal now "
                + $"reaches {component} — which has NO net, on the promise this client kept. Give the component "
                + "a DomainAction net and drop it from RejectionCaughtInClient.");
        }
    }
}
