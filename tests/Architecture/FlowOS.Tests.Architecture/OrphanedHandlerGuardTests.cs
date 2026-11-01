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
        // #5160 (2026-09-06): AddEventParticipantOnVenuelessBookingConfirmedHandler now calls
        // AddEventParticipantToClientBaseHandler from an IOutboxEventHandler on BookingConfirmed,
        // filtered to the venue-less (TenantId-null) case #5158/#5159 made reachable. Entry removed —
        // the handler has a caller.
        // #5242: the six LearningPaths handlers (#4900) came off this list when ILearningPathClient /
        // IEnrollmentClient began naming them — this guard counts any non-wiring file that names a
        // handler as its caller, so the clients ARE the caller it measures. The pages that surface them
        // are still #4900's C3/C5/C6.
        // #4953 wired EstablishTeacherEdgeHandler/SeverTeacherEdgeHandler/GetStudentsForTeacherHandler
        // (TeacherStudentEdgeClient — StudentDetail's «Прибрати» for Sever, PractitionerDetail's «Зробити
        // учнем» for Establish, GetStudentsForTeacherHandler as the idempotency gate behind it) and
        // restored NewStudentsId to FeedGroupPolicy's Teacher role. All three removed from this list —
        // they have real callers now.
        // #4902: #2559 CLOSED, and unlike the LearningPaths six above, nothing ever named a successor for
        // these four — an investigation, not a design, so batched into one issue rather than four guesses.
        // #5023 resolved all four: one was already owned by an existing issue, the other three got their
        // own scoped issue rather than staying pointed at the investigation itself.
        // #5329 wired RevokeRelationshipChannelHandler — TeacherStudentEdge now persists IsChannelOpen
        // (set by RevokeChannel(), idempotent), and TeacherStudentEdgeClient.RevokeChannelAsync calls the
        // handler from the new /me/settings «Доступ вчителів» category (TeacherChannelSettingsBody, read
        // via the new GetTeachersWithOpenChannelForStudentHandler). Removed from this list — it has a
        // real caller now. The real-consumer half of DEC-123 point 3 is recorded as DEC-124 instead (no
        // platform-scoped delivery pipeline exists for a narrower consumer to act through — see
        // docs/domain/decision-log.md), which is why TeacherEdgeDeliveryReadGuardTests still lists zero
        // consumers even after this change.
        // #5163's IssueSubscriptionInvoiceHandler / ConfirmSubscriptionInvoiceSettlementHandler came OFF
        // this list in #5202: SubscriptionsPage.razor (docs/ui/pages/platform/subscriptions/spec.md,
        // canon-updated spec-first) is now the caller of both, resolving #5163's own named open question
        // (who confirms, on what screen) as an /platform/subscriptions admin action.

        // ── Messenger module foundation (#3706): domain+application scaffold, deliberately stopping short
        // of UI/OAuth wiring (owner decision, #3680's decomposition). ConnectMessengerPageHandler and
        // DisconnectMessengerPageHandler came off this list in #3709, and RevokeMessengerIdentityBinding-
        // Handler is wired via MessengerConnectClient.DisconnectAsync.
        // #4902 (2026-09-03): CreateActiveMessengerIdentityBindingHandler is REMOVED from this list, not
        // redirected — #3854's "follow-up Feature" (#3858) shipped, and its real inbound-webhook handler
        // (BindMessengerIdentityHandler) does the create/reconnect job this handler used to do, as part of
        // resolving a Pending binding. The old handler had no gap left to fill, so it and its dead command
        // were deleted outright (docs/architecture/messenger-identity-binding.md updated to match).
        // #5024 (2026-09-07): MarkMessengerPageDegradedHandler/MarkMessengerPageHealthyHandler are REMOVED
        // from this list — the "its adapter decides" citation named a caller that never existed.
        // MetaGraphMessengerSender now classifies a Send API failure's HTTP status (401/429/503 -> a
        // "meta_*" code, else generic) instead of only Meta's JSON error envelope, and
        // MessengerNotificationDispatchWorker.ProcessOneAsync calls both handlers around every send:
        // ProviderError -> MarkMessengerPageDegradedHandler, a send that gets through -> always
        // MarkMessengerPageHealthyHandler (a Degraded connection is still attempted, so success there IS
        // the recovery signal — mirrors PractitionerCalendarPullSyncJob's TenantIntegration.MarkDegraded
        // precedent, minus its Syncing tri-state, which MessengerPageConnection has no equivalent of).

        // ── Newly visible once the enumeration stopped starting from the registration (#3664) ──────────
        // These thirteen were invisible to the old guard PRECISELY BECAUSE they are unregistered. Nine of
        // them are exercised by unit tests and by nothing else.
        // #3932 removed RemoveWalkInPartHandler from this list: slice c landed, and AttendanceAdminClient
        // .RemoveWalkInAsync resolves it from the roster's «Прибрати» key.
        // #3173 removed the external-provider trio: ConnectExternalProviderHandler and
        // RefreshExternalTokenHandler are now reached by IntegrationsGoogleConnectEndpoints /
        // GoogleCalendarTokenRefreshCoordinator; DisconnectExternalProviderHandler was deleted rather
        // than wired (ExternalAccount.Disconnect's doc comment records why).
        // #3741 removed both: the storefront purchase page (/s/{Slug}/buy/{PlanId}) is the caller they were
        // waiting for, and it registers them in the same commit it consumes them (#3096 rule).
        // #6408 removed MarkPosChargeCompletedHandler/MarkPosChargeFailedHandler: ConfirmTerminalChargeHandler calls
        // both, and the monobank T2P callback endpoint resolves it.
        // #6424 removed both InitiatePosChargeHandler and StartMonobankTerminalChargeHandler: the desk charge UI
        // (EventDetail's phase 3, RecordPaymentSheet's «Термінал» method) is their caller now, registered together
        // with it in the same commit (#3096 rule).
        // #6425 — the T2P refund's own version of the SAME shape #6406-6409 used before #6424 wired the charge
        // side: backend (Start/Confirm handlers, the reconciliation sweep) landed ahead of its entry point.
        // ConfirmMonobankTerminalRefundHandler is NOT here — ReconcileTerminalRefundsHandler already calls it
        // (registered together, same commit), so the reconciliation sweep is its real caller today, independent
        // of any UI. Only the START half has none yet.
        ["StartMonobankTerminalRefundHandler"] = "#6530 — T2P refund desk entry point (canon spec + mockup first), not yet built",

        // TRC-ICAL-FEED-001 (#4398) — the public iCal feed epic is four vertical Tasks: Scheduling flag +
        // query (#4403), token issuance (#4404), the Web .ics endpoint (#4405, shipped —
        // GetPublishedSessionsForFeedHandler's caller is FlowOS.Web.Integrations.IcalFeedEndpoints), and
        // the per-session toggle (#4406, then #5025) — SetSlotIncludeInPublicFeedHandler's intended caller.
        // #4902 (2026-09-03): #4406 CLOSED without delivering that toggle — its DoD covered only the
        // feed-level enable/disable/regenerate section (IssueFeedToken/RegenerateFeedToken/
        // DisableFeedToken), never a per-session include/exclude control. #5025 shipped it, and NOT in
        // Settings: the flag belongs to one ScheduleSlot, so it is a dock key on SlotDetail
        // («Прибрати зі стрічки»/«Додати в стрічку») reaching the handler through
        // IScheduleAdminClient.SetSlotIncludeInPublicFeedAsync. Entry removed — the handler has a caller.

        // TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4397) — the Studio shared Google Calendar sync Feature's
        // command layer (#4411), landed ahead of the Settings UI toggle that will call it — same shape as
        // the iCal feed tasks above.
        ["ActivateTenantCalendarSyncHandler"] = "#7978 — Settings UI calendar sync toggle, not yet built (the command layer is #4397, closed)",
        ["DeactivateTenantCalendarSyncHandler"] = "#7978 — Settings UI calendar sync toggle, not yet built (the command layer is #4397, closed)",

        // TRC-INTEREST-001 (#6232) — the session-interest command layer, landed ahead of the surfaces that call
        // it. Each entry names the issue that builds its caller. #6292 wired RequestSessionInterestHandler to
        // PractitionerDetail's new «Запросити на заняття» key, so it is no longer an orphan.
        // TRC-COLLAB-RECOMMEND-001 (#6775) — the collaboration-recommendation command layer, landed ahead of the
        // surfaces that call it. Each entry names the issue that builds its caller; remove it when that lands.
        ["RecordPlatformContactDisclosureHandler"] = "#6562 — StudentDetail's gated, audited contact read is its only caller (DEC-153 piece 3); remove this entry when #6562 wires it",
        ["CancelBookingMovedOnlineHandler"] = "#7385 — the student cancel sheet that offers «перенесено онлайн» when the window has passed is the UI follow-up (#7361/#7353); the handler is ready for it",
        ["SetSlotMeetingLinkHandler"] = "#7980 — online-class link repair; the edit-mode control that calls it is slice 4 of DEC-163 (#6978, closed), remove this entry when #7980 lands",

        // #4577 shipped the teacher-facing READ/toggle surface (now PeopleSettingsBody, via
        // IPeopleClient, #6950) — GetClientRelationshipsForTeacherHandler and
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
        // TelegramSettingsBody's Announcement groups section — all three are registered and reached by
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

        // #5356 built StartSigningSessionHandler/SubmitSignedArtifactHandler ahead of their caller; #5363
        // wired both through the new FlowOS.Web.Billing.SigningClient (ADR-0014, same pattern as
        // SubscriptionBillingClient), reached from the «Документи до підпису» section on
        // SubscriptionSettingsBody. Removed from this list — they have a real caller now.

        // #6037 built RetrySigningHandler ahead of its caller, same shape as StartSigningSessionHandler/
        // SubmitSignedArtifactHandler above. #6038 wired it through SigningClient.RetrySigningFor*Async,
        // reached from the VerificationFailed row's retry button on SubscriptionSettingsBody. Removed
        // from this list — it has a real caller now.

        // #6036 built SetSignerIdentityHandler ahead of its caller, deliberately: the two outbox handlers
        // that need a signer identity on file (PeriodActSigningRequestOnSettlementHandler,
        // LicenceContractSigningRequestOnActivationHandler) only READ Subscription.SignerIdentity and
        // cannot themselves prompt a live user for it. #6084 wired it through SubscriptionBillingClient.
        // SetSignerIdentityFor*Async, reached from the new «Особа, що підписує» section on
        // SubscriptionSettingsBody. Removed from this list — it has a real caller now.

        // #6213's ResolveOrCreateUnlinkedClientHandler — removed from this list by #6215, which built the
        // checkbox-OFF caller (BookingPage.razor's VerifyAndBookGuestAsync).

        // #7449 (A2, chain A): the module is built end to end — domain (#7837), application (#7838), persistence and the DI/startup
        // wiring (this slice) — and the four handlers are registered and resolvable. What does not exist yet is a CALLER: the
        // first one is the «Вхідні» screen (A6, #7459), whose Web client (ADR-0014: a per-operation scope) composes them. They
        // come off this list in the commit that wires that client. A deferral with a name, not a verdict.
        ["GetClosedActionsQueryHandler"] = "#7459 — the «Вхідні» screen (A6) is the first caller",
        ["ListRentChargesForLandlordHandler"] = "#7354 — the host's «Оплати → Оренда» screen is the first caller (#7388 built the query; the landlord must come from the session, never a request field)",
        // #7397 built the owner's reward rules end to end — domain, application, persistence, and the award path that READS them, which is
        // reached today by the four LearningPaths consumers. What has no caller is the owner's side: the screen «за що → що» that creates,
        // edits and deactivates a rule. It has no canon yet (spec and mockup first, the hard gate of AGENTS.md → UI), so it cannot be written
        // in the same change, and a Web client that resolves these per operation (ADR-0014) is its first piece. They come off this list in
        // the commit that wires that client. A deferral with a name, not a verdict.
        ["CreateRewardRuleHandler"] = "#7401 — the owner's rule screen «за що → що» (W8-06) is the first caller; the owner comes from the session, never a request field",
        ["UpdateRewardRuleHandler"] = "#7401 — the owner's rule screen is the first caller",
        ["SetStudioInstructorShowOnPublicPageHandler"] = "#7443 — the leader's sheet (layer 3 of the stack) is the first caller",
        ["ReplaceInstructorOnFutureClassesHandler"] = "#7443 — «Замінити на N заняттях» in the removal sheet (layer 4 of the stack) is the first caller",
        ["GetStudioLeadersHandler"] = "#7443 — the leaders list (layer 2 of the stack) is the first caller",
        ["UpdateStudioInstructorHandler"] = "#7443 — the leader's sheet in settings «Ведучі» is the first caller (#7436 built the command layer)",
        ["ArchiveStudioInstructorHandler"] = "#7443 — «Прибрати з простору» in the leader's sheet is the first caller (#7436 built the command layer)",
        ["AnonymiseStudioInstructorHandler"] = "#7443 — the leader's sheet is the first caller; anonymising is at the person's request (#7436 built the command layer)",
        ["DeactivateRewardRuleHandler"] = "#7401 — the owner's rule screen is the first caller",
        ["GetOwnerRewardRulesQueryHandler"] = "#7401 — the owner's rule screen is the first caller",
        ["DeclineHallRentalHandler"] = "#7360 — the host's «Зали і Запити на оренду» screen is the first caller (#7337 built the handler)",
        ["CancelHallRentalHandler"] = "#7389 — the one-operation cancel of a rental (the class first, then HallRentalCancelled) is the first caller (#7337 built the handler)",
        // #7422 — the SlotHostingRequest command layer, landed ahead of the «Організатор»-row surfaces that call it
        // (DEC-249 D21-K1). The teacher's «Надіслати студії» send and the studio's «Потребує дії» confirm/decline/
        // cancel actions are #7431, whose canon spec+mockup is the hard gate before the Web client (ADR-0014) is
        // written. ConfirmSlotHostingRequestHandler is not here — ScheduleSlot.CreateHostedClass names it as its one
        // producer, which the guard counts as a caller. The expiry sweeper calls ExpireDueSlotHostingRequestsHandler.
        ["SendSlotHostingRequestHandler"] = "#7431 — the teacher's «Надіслати студії» on the event wizard's organiser row is the first caller; the requester comes from the session, never a request field",
        ["CancelSlotHostingRequestHandler"] = "#7431 — the teacher's and studio's «Скасувати» on the pending request is the first caller (this task built the handler)",
        // #7427 — the leader-replacement command layer, landed ahead of the surfaces that call it (DEC-255). The host's sheet «Заміна викладача» and the actions in
        // «Потребує дії» («Прийняти / Відмовитись», «Замінити») are #7432, which is blocked by this task; the student's free cancel is on #7432 too.
        ["ReplaceLeaderHandler"] = "#7432 — the host's «Призначити» for an instructor in the sheet «Заміна викладача» is the first caller",
        ["RequestSubstitutionHandler"] = "#7432 — the host's «Попросити» for a teacher (and the leader's «Знайти заміну») in the sheet «Заміна викладача» is the first caller; the requester comes from the session",
        ["CancelSubstitutionHandler"] = "#7432 — the host's «Попросити іншого» on «Потрібна заміна» is the first caller; the actor comes from the session",
        ["AcceptSubstitutionHandler"] = "#7432 — the teacher's «Прийняти» in her «Потребує дії» is the first caller; the actor comes from the session, never a request field",
        ["DeclineSubstitutionHandler"] = "#7432 — the teacher's «Відмовитись» in her «Потребує дії» is the first caller; the actor comes from the session, never a request field",
        ["CancelBookingLeaderReplacedHandler"] = "#7432 — the booked person's «Скасувати безкоштовно / Залишитись» (board SubstStudent) is the first caller, the second member of «заняття змінено хостом» beside CancelBookingMovedOnlineHandler",
        ["ResumeMembershipHandler"] = "#8676 — layer 2/2: POST /memberships/{id}/resume and the «Resume» action in MembershipDetail are the first caller (src/Web/** is board-gated; remove this entry in that change)",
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
