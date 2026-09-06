using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture;

// #2559 — a handler that nobody resolves is a feature nobody can use.
//
// Each one has exactly TWO references in the whole repository: its own definition, and its registration
// line. No endpoint, no page, no caller. The code compiles, it is wired, and no user will ever reach it:
//
//   · the waitlist NEVER PROMOTES ANYONE      (PromoteFromWaitlistHandler)
//   · LearningPaths is unreachable ENTIRELY   (enrol · withdraw · mark-step · progress · list · read)
//   · a follower CANNOT BE BLOCKED            (Block/UnblockFollowerHandler)
//
// This was the third instance of one shape in a single day, alongside a query that had never once executed
// against a database (#2519) and a dock key offered for a transition the domain refuses (#2520). The shape:
// THE CODE IS THERE, IT BUILDS, IT IS REGISTERED — AND IT IS UNREACHABLE. Neither a test nor a screenshot
// can see it, because there is no button. It is visible only to the question "who calls this?".
//
// And no class diagram can show it either: a diagram draws what exists, never what is reached. That is
// precisely why this is a guard and not a review checklist.
//
// ── #3664: THE GUARD ENUMERATED THE WRONG SET, AND "FIX" MEANT LEAVING IT ────────────────────────────
//
// The original guard started from the REGISTERED handlers and asked which had no caller. That proves a
// particular case — "among the registered ones, none is dangling" — while claiming a rule: "no feature is
// unreachable". Exactly one step separates them, and it looks like a fix: unregister it. The build goes
// green and the unreachable code stays.
//
// Observed live on #3639 (2026-08-06). The guard rightly failed CI on SetPaymentExpirySeatPolicyHandler.
// The first fix removed the DI registration; CI went green. A grep WITH A CONTROL then showed at 9139e30d
// that SetPaymentExpirySeatPolicy occurred exactly ONCE in the repository — its own definition — while the
// control GetPaymentExpirySeatPolicy occurred four times, proving the grep could find real references. The
// command and its handler went on compiling, registered nowhere and called by nobody. A HUMAN caught that
// and deleted the code (482c2a91). The guard did not, and next time there may be no human.
//
// So the enumeration now starts from every handler DECLARED under src/, registered or not. Unregistering
// no longer moves anything out of scope, because registration is not what is being measured — reachability
// is. The risk was never the dead bytes: the next person to see a Set*Command in the tree will reasonably
// assume the operation is supported and build on it. Dead code that looks alive costs more than absent code.
//
// TWO THINGS DO NOT COUNT AS REACHABILITY, both measured rather than assumed:
//
//   · A UNIT TEST IS NOT A CALLER. Test projects are outside the enumerated tree entirely. Nine of the
//     thirteen handlers this extension newly caught are exercised by unit tests and by nothing else — a
//     handler can be green in CI and still have no way in from the product.
//   · AN INTERFACE REGISTRATION IS. AddScoped<ITelegramUpdateHandler, TelegramCancelBookingHandler>() wires
//     a handler that is resolved through its interface and never named by a caller. The four Telegram
//     handlers are genuinely reached that way, so treating them as orphans would have been a false positive
//     — which is how a guard gets switched off. Their reachability rests on something resolving the
//     interface; that is a different rule and not this one's to assert.
//
// Legitimate unregistered handlers exist: a scaffold for the next surface, code behind a flag, an extension
// point. So this is not a ban — it is a requirement to NAME THE REASON, the same way the repo already treats
// a [Fact(Skip = ...)] with a tracking issue. Silent existence is what must be impossible.
public sealed class OrphanedHandlerGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly Regex Declaration = new(
        @"^\s*(?:public|internal)\s+(?:sealed\s+)?(?:abstract\s+)?class\s+([A-Za-z0-9_]*Handler)\b",
        RegexOptions.Compiled | RegexOptions.Multiline);

    // AddScoped<IFoo, FooHandler>() — resolved through the interface, so no caller ever names the type.
    private static readonly Regex InterfaceRegistration = new(
        @"Add(?:Scoped|Transient|Singleton)<\s*I[A-Za-z0-9_]+\s*,\s*([A-Za-z0-9_]*Handler)\s*>",
        RegexOptions.Compiled);

    private static readonly Regex TrackingIssue = new(@"#\d+", RegexOptions.Compiled);

    // Known-unreachable. Each must be WIRED or DELETED — an unreachable handler is not neutral: it is still
    // built, tested, migrated and kept honest, in exchange for nothing.
    //
    // EVERY ENTRY NAMES A TRACKING ISSUE, and that is asserted below, not merely encouraged (#3664). A bare
    // name is how an allowlist rots into a place where names go to be forgotten — the failure mode of every
    // allowlist ever written. Prefer an OPEN issue: two of these entries exist only because extending the
    // guard found handlers whose recorded reason pointed at a CLOSED issue, so nothing would ever have
    // brought anyone back to them (#3932, #3933 were filed for exactly that).
    //
    // #3933 is the one to read before filing the next such stub, because a closed issue in a reason is TWO
    // different situations and they need opposite answers. #3933 read the reason's closed #3026, concluded
    // "the remaining gap is unowned", and proposed building the surface or deleting the handlers. Neither
    // was needed: #1313 had DEFERRED the connect half into #3173 — open, a Feature, on epic #453 — whose
    // own «Design sources reviewed» already names these three handlers as what it will wire. The gap was
    // owned the whole time, three weeks before #3933 was filed. So when a reason names a closed issue, look
    // for its SUCCESSOR before concluding the work is abandoned: an issue closes when its scope ships, and
    // a deferral leaves a live follow-up behind that the code comment does not know about. Deleting on the
    // first reading would have thrown away an open Feature's application layer, tests and all.
    private static readonly Dictionary<string, string> KnownOrphans = new(StringComparer.Ordinal)
    {
        // ── #2559, the original nineteen ──────────────────────────────────────────────────────────────
        // PromoteFromWaitlistHandler came OFF this list when it was wired: BookingCancelled now says which
        // seat freed up, and WaitlistPromotionOnCancellationHandler answers it. RevokeTelegramBindingHandler
        // came off too (#2570) — «Відключити» in notification settings reaches it, and that is a privacy
        // control, not a convenience. The list shrinking with each fix is the only thing keeping it honest.
        // #5022 (2026-09-05): re-read #4952's shipped implementation (PR #4959) rather than trusting
        // DEC-107 point 3's premise that the remaining gap was "a caller/surface design, not a domain
        // gap". It is not: Booking.Create and ActOccurrence.Open/OpenOnSchedule both still require a
        // non-nullable TenantId, and #4952's own ClassLifecycleSweeper change explicitly skips a
        // tenantless slot rather than guess at a tenantless attendance model — so there is still no
        // event anywhere that fires "a person participated in a venue-less event". Redirected to #5126,
        // which names that gap precisely instead of repeating DEC-107's now-corrected premise (see the
        // correction note under DEC-107 in docs/domain/decision-log.md).
        ["AddEventParticipantToClientBaseHandler"] =
            "#5126 — INV-REL-002/DEC-032's no-studio ClientBase path. DEC-107 point 3 assumed #4952 left only "
            + "a caller/surface design; #4952's own ClassLifecycleSweeper change shows attendance occurrence "
            + "anchoring, like Booking.Create, is still tenant-required end to end, so no tenantless "
            + "booking/attendance signal exists yet for this handler to react to. Not the same scope as the "
            + "trio below: DEC-107 point 4 split those into #4953, and DEC-097 ruling 5 forbids an automatic "
            + "edge on participation on CONSENT grounds, which dropping the tenant does not supply",
        // #4902: #2559 CLOSED. Successor #4900 (open Epic, M5) was filed specifically for this gap — its
        // own body names 5 of these 6 handlers (missing GetPublishedLearningPathQueryHandler), but its
        // planned-children scope is "remove LearningPaths from KnownOrphans" wholesale, so all six point
        // here; #4900 should still be corrected to list the sixth explicitly.
        ["EnrolStudentHandler"] = "#4900 — LearningPaths is unreachable entirely",
        ["WithdrawEnrollmentHandler"] = "#4900 — LearningPaths is unreachable entirely",
        ["MarkStepCompleteHandler"] = "#4900 — LearningPaths is unreachable entirely",
        ["GetEnrollmentProgressQueryHandler"] = "#4900 — LearningPaths is unreachable entirely",
        ["GetPublishedLearningPathQueryHandler"] = "#4900 — LearningPaths is unreachable entirely",
        ["GetStudentEnrollmentsQueryHandler"] = "#4900 — LearningPaths is unreachable entirely",
        ["EstablishTeacherEdgeHandler"] =
            "#4953 — the channel-right SURVIVES DEC-097's owner ruling Q5 (confirmed on #4908, not a "
            + "deliberately-separate-forever surface as this entry once read against closed #2559). This "
            + "entry pointed at #4921's missing no-studio event flow until DEC-107 point 4, and that was "
            + "MEASURABLY the wrong blocker: both sides of this command are PlatformActorId, no tenant "
            + "appears in the signature, and the blueprint (§4, One graph two lenses) describes it as the "
            + "teacher's own action in the teacher's own space. What is missing is a SCREEN, not an event "
            + "flow — and who may establish the edge at all is #4953's own open design question",
        ["SeverTeacherEdgeHandler"] = "#4953 — same gap as EstablishTeacherEdgeHandler: no teacher-space screen",
        ["GetStudentsForTeacherHandler"] = "#4953 — same gap as EstablishTeacherEdgeHandler: no teacher-space "
            + "screen. NOT the same type as GetNewStudentsForTeacherHandler (Queries/GetNewStudentsForTeacherQuery.cs), "
            + "which reads the same table with a Take limit and IS wired into NewStudentsFeedSource — that one "
            + "isn't in this list because it has a caller; the cell it feeds just isn't resolved for any "
            + "teacher today (#4908 stopped FeedGroupPolicy.Resolve from offering it as an always-empty tab)",
        // #4902: #2559 CLOSED, and unlike the LearningPaths six above, nothing ever named a successor for
        // these four — an investigation, not a design, so batched into one issue rather than four guesses.
        // #5023 resolved all four: one was already owned by an existing issue, the other three got their
        // own scoped issue rather than staying pointed at the investigation itself.
        ["RevokeRelationshipChannelHandler"] = "#4953 — confirmed the SAME gap as EstablishTeacherEdgeHandler/"
            + "SeverTeacherEdgeHandler above, not merely adjacent: this is the student's own channel-revoke "
            + "action, and #4953 already names this exact handler in its own acceptance criteria",
        ["GetCollaborationHandler"] = "#5128 — dead-code disposition, not a design gap: the sibling plural "
            + "handler (GetCollaborationsByActorHandler) IS wired into CollaborationsPage.razor, and "
            + "page-canon (docs/ui/pages/practitioner/collaborations/spec.md §8, #4970) explicitly rejects "
            + "the master-detail view this singular by-id handler would serve",
        ["SetSlugHandler"] = "#5129 — needs real UX design before wiring, not trivial: the practitioner's "
            + "public profile route is keyed by slug (docs/ui/pages/p/[slug]/spec.md), so a slug-change "
            + "control needs uniqueness feedback and an explicit broken-link warning; no canon exists yet",
        ["GetPaymentProviderConnectionQueryHandler"] = "#5130 — redundant with the plural "
            + "GetPaymentProviderConnectionsQuery, which IS wired into PaymentsSettingsBody.razor via "
            + "list-then-filter; no caller legitimately wants a single-provider read instead",
        // #5163 shipped the domain+application layer for the no-acquirer, bank-transfer subscription
        // settlement path (ADR-0020) deliberately with no UI — a Domain Engineer task, not domain:ui, and
        // the DoD's own named open question ("who confirms, on what screen") is an owner decision, not
        // something to guess at here. #5202 is that follow-up: wire a checkout entry point for a
        // first-purchase invoice and an admin confirm action (canon-first, since /platform/subscriptions'
        // own spec currently states "No charge, refund, or status action").
        ["IssueSubscriptionInvoiceHandler"] = "#5202 — no checkout entry point exists yet for a first-purchase "
            + "or renewal invoice; #5163 shipped the domain+application layer only",
        ["ConfirmSubscriptionInvoiceSettlementHandler"] = "#5202 — no admin confirm action exists yet; #5163's "
            + "own open question (who confirms, on what screen) is an owner/canon decision for #5202 to resolve, "
            + "not this handler's own task to guess at",

        // ── Messenger module foundation (#3706): domain+application scaffold, deliberately stopping short
        // of UI/OAuth wiring (owner decision, #3680's decomposition). ConnectMessengerPageHandler and
        // DisconnectMessengerPageHandler came off this list in #3709, and RevokeMessengerIdentityBinding-
        // Handler is wired via MessengerConnectClient.DisconnectAsync.
        // #4902 (2026-09-03): CreateActiveMessengerIdentityBindingHandler is REMOVED from this list, not
        // redirected — #3854's "follow-up Feature" (#3858) shipped, and its real inbound-webhook handler
        // (BindMessengerIdentityHandler) does the create/reconnect job this handler used to do, as part of
        // resolving a Pending binding. The old handler had no gap left to fill, so it and its dead command
        // were deleted outright (docs/architecture/messenger-identity-binding.md updated to match).
        ["MarkMessengerPageDegradedHandler"] = "#5024 — its adapter decides a connection is degraded",
        ["MarkMessengerPageHealthyHandler"] = "#5024 — its adapter decides a connection is healthy",

        // ── Newly visible once the enumeration stopped starting from the registration (#3664) ──────────
        // These thirteen were invisible to the old guard PRECISELY BECAUSE they are unregistered. Nine of
        // them are exercised by unit tests and by nothing else.
        // #3932 removed RemoveWalkInPartHandler from this list: slice c landed, and AttendanceAdminClient
        // .RemoveWalkInAsync resolves it from the roster's «Прибрати» key.
        // The external-provider trio points at #3173, not at #3933 that was filed for it (see below).
        ["ConnectExternalProviderHandler"] =
            "#3173 (open) — the connect/OAuth flow is its intended caller. #3026 deliberately did NOT "
            + "register it, correctly: registering would only make unreachable code look wired",
        ["DisconnectExternalProviderHandler"] = "#3173 — same decision as ConnectExternalProviderHandler",
        ["RefreshExternalTokenHandler"] =
            "#3173 — unreachable since a92ce270 (#167); the OAuth flow that refreshes a token is what "
            + "reaches it, so it is the same Feature's work and #3173 names it in its criteria",
        // #3741 removed both: the storefront purchase page (/s/{Slug}/buy/{PlanId}) is the caller they were
        // waiting for, and it registers them in the same commit it consumes them (#3096 rule).
        ["InitiatePosChargeHandler"] = "#2873 — the in-person POS charge UI is its intended caller",
        ["MarkPosChargeCompletedHandler"] = "#2873 — the in-person POS charge UI is its intended caller",
        ["MarkPosChargeFailedHandler"] = "#2873 — the in-person POS charge UI is its intended caller",

        // TRC-ICAL-FEED-001 (#4398) — the public iCal feed epic is four vertical Tasks: Scheduling flag +
        // query (#4403), token issuance (#4404), the Web .ics endpoint (#4405, shipped —
        // GetPublishedSessionsForFeedHandler's caller is FlowOS.Web.Integrations.IcalFeedEndpoints), and
        // the per-session toggle (#4406, then #5025) — SetSlotIncludeInPublicFeedHandler's intended caller.
        // #4902 (2026-09-03): #4406 CLOSED without delivering that toggle — its DoD covered only the
        // feed-level enable/disable/regenerate section (IssueFeedToken/RegenerateFeedToken/
        // DisableFeedToken), never a per-session include/exclude control. #5025 shipped it, and NOT in
        // Settings: the flag belongs to one ScheduleSlot, so it is a dock key on SlotDetail
        // («Прибрати з фіду»/«Додати у фід») reaching the handler through
        // IScheduleAdminClient.SetSlotIncludeInPublicFeedAsync. Entry removed — the handler has a caller.

        // TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4397) — the Studio shared Google Calendar sync Feature's
        // command layer (#4411), landed ahead of the Settings UI toggle that will call it — same shape as
        // the iCal feed tasks above.
        ["ActivateTenantCalendarSyncHandler"] = "#4397 — Settings UI calendar sync toggle, not yet built",
        ["DeactivateTenantCalendarSyncHandler"] = "#4397 — Settings UI calendar sync toggle, not yet built",

        // #4577 shipped the teacher-facing READ/toggle surface (ClientRelationshipsSettingsBody, via
        // IClientRelationshipsClient) — GetClientRelationshipsForTeacherHandler and
        // SetTeacherClientVisibilityHandler have real callers now and are removed from this list. The
        // OTHER flow — GetStudentsForTeacherHandler/EstablishTeacherEdgeHandler/SeverTeacherEdgeHandler
        // above — is a genuinely separate surface (DEC-097 owner ruling Q5: TeacherStudentEdge carries the
        // channel-right, TeacherClientAct the append-only fact — the two answer different questions and
        // convergence is a distinct future decision). #4908 (2026-09-01) corrected the reason this entry
        // used to give: it is NOT "deliberately separate and done". DEC-107 point 4 (2026-09-02) corrected
        // the replacement in turn — the trio does not wait on AddEventParticipantToClientBaseHandler's own
        // missing caller (#4921) either. Both sides of its commands are PlatformActorId and no tenant
        // appears in any signature, so what it lacks is a teacher-space SCREEN (#4953), not an event flow.

        // #4527 (T2 of #4504, studio bot in groups) — Application layer only, deliberately ahead of its
        // callers. #4528 (T3) wired ConfirmTelegramAnnouncementChannelHandler's real GetChatMemberAsync
        // implementation and the DI registrations — TelegramConfirmAnnouncementCommandHandler now reaches
        // it through the registered ITelegramUpdateHandler, so both came off this list. #4529 (T4) wired
        // IssueTelegramGroupLinkCodeHandler/ListTelegramAnnouncementChannelsHandler/
        // RevokeTelegramAnnouncementChannelHandler through TelegramAdminClient into
        // TelegramSettingsBody's Announcement channels section — all three are registered and reached by
        // a real caller now, so all three come off this list.

        // ── Leasing/HostLease (#4626): all five handlers were wired by #4646 — Propose by the studio's
        // §4a form (/practitioner/host-leases/new), Withdraw/End by HostLeaseDetail on the «Оренда» feed
        // cell, and Accept/Decline by the grantee's own cross-tenant page (/practitioner/host-leases),
        // which is the only surface that can carry the acting actor the consent check reads.

        // ── Leasing (#4625/#4642/#4647): SettleRentChargeHandler/WaiveRentChargeHandler were wired by
        // #4642 (RentChargeDetail, on the landlord's «Оплати» feed cell), and RecordRentChargeHandler/
        // CancelRentChargeHandler by #4647 (raised on a rented occurrence's ScheduleCreated, cancelled on
        // ClassCancelled, sharing one idempotency key between the raiser and the canceller). All four now
        // have real callers — the Leasing section of this list is empty.

        // ── Data export (#4617 + #4619): the whole automated path is wired now. #4619 built the Web
        // orchestration these five were waiting for — BeginDataExportPackageAssemblyHandler assembles,
        // stores and builds; the delivery trackers record the transport's verdict; the download endpoint
        // presents the token — so all five come off this list. ExportTrustHistoryHandler comes off with
        // them for a different reason than the one that put it here: DataExportPackageAssembler calls it
        // as part of a person's own dossier, which is the self-service surface DEC-089 asked for, while
        // the SIGNED portable export (#4361) is still unbuilt and unaffected by this.
    };

    [Fact]
    public void NoHandlerExistsWithoutACallerOrANamedReason()
    {
        var src = Path.Combine(RepoRoot, "src");
        var text = Directory
            .EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToDictionary(f => f, File.ReadAllText);

        // Start from what is DECLARED, not from what is registered — unregistering must not be an exit.
        var declared = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (file, content) in text)
            foreach (Match m in Declaration.Matches(content))
                declared.TryAdd(m.Groups[1].Value, file);

        var resolvedThroughInterface = text.Values
            .SelectMany(t => InterfaceRegistration.Matches(t).Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);

        var orphans = new List<string>();

        foreach (var (handler, _) in declared)
        {
            if (resolvedThroughInterface.Contains(handler))
                continue;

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

        var appeared = orphans.Where(o => !KnownOrphans.ContainsKey(o)).OrderBy(o => o, StringComparer.Ordinal).ToList();
        var resolved = KnownOrphans.Keys.Where(k => !orphans.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();

        Assert.True(
            appeared.Count == 0,
            "A handler exists that NOBODY resolves — it is a feature no user can reach, and neither a test "
            + "nor a screenshot can see that, because there is no button (#2559/#3664). Wire it to a caller, "
            + "or delete it. Unregistering it is NOT a fix: this guard enumerates declared handlers, so "
            + "removing the DI line leaves it here. If the handler is a deliberate scaffold, add it to "
            + "KnownOrphans WITH a tracking issue.\n  " + string.Join("\n  ", appeared));

        // Wiring one is a win, and the list must shrink with it.
        Assert.True(
            resolved.Count == 0,
            "These handlers now HAVE callers — remove them from KnownOrphans so the list keeps meaning what "
            + "it says (#2559):\n  " + string.Join("\n  ", resolved));
    }

    [Fact]
    public void EveryAllowlistedOrphanNamesATrackingIssue()
    {
        var unexplained = KnownOrphans
            .Where(e => !TrackingIssue.IsMatch(e.Value))
            .Select(e => e.Key)
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            unexplained.Count == 0,
            "An allowlisted orphan must NAME THE REASON it is allowed to exist unreached, with a tracking "
            + "issue (#N) — the same rule the repo applies to [Fact(Skip = ...)]. Without it the allowlist "
            + "silently becomes the place names go to be forgotten, which is the defect #3664 is about, not "
            + "a cosmetic concern:\n  " + string.Join("\n  ", unexplained));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
