// SPDX-License-Identifier: Apache-2.0
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using BookingSubjectKind = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind;
using BookingStatus = FlowOS.Modules.Booking.Domain.Entities.BookingStatus;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Localization;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using PractitionerActRole = FlowOS.Modules.Practitioner.Domain.TrustLedger.ActRole;
using PractitionerTrustSubjectRef = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustSubjectRef;
using TrustActType = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustActType;
using TrustEdgeKind = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustEdgeKind;
using WeightConfigVersion = FlowOS.Modules.Practitioner.Domain.TrustLedger.WeightConfigVersion;

namespace FlowOS.Web.Student;

// One edge the student may still appraise on a finished act, already named for display. Subject is the
// opaque PlatformActorId of the teacher/host; Sentiment is chosen on the page (null = no signal).
public sealed record ReflectionEdgeView(Guid Subject, ActRole EdgeKind, string DisplayName, string About, string? MediaRef = null);

// The participant's presence state on a sealed act, which decides whether the closing form shows the
// presence gate first and, if so, which post-seal path «Так» takes (#3144/#3155).
public enum ClosingPresence
{
    // Already recorded Present (a host roster mark, or an earlier self-attest). The presence gate is
    // SKIPPED — the host is the arbiter — and the form opens straight on the trust question.
    Settled,

    // A TIMEOUT recorded this participant NotFulfilled (no one confirmed before the class sealed). «Так»
    // → SelfAttestAfterSeal raises their own part to Present. A HOST-recorded non-fulfilment never
    // classifies here — the host's word is final and is not the participant's to reopen.
    SelfAttestable,

    // The participant holds a confirmed booking but no part was ever laid (the roster was not
    // pre-populated from the booking). «Так» → JoinBySelfAttest stands up their Present part.
    Joinable,

    // A Present, host-marked walk-in whose trust edges are still DORMANT (#3241/#3089 anti-gaming — a
    // walk-in's host-mark is the sole source AND the beneficiary). «Так» → CorroborateWalkInAfterSeal
    // (#4068) wakes the edges. Routing this case to Settled instead would show an empty trust step
    // (PendingReflectionEdgesFor yields nothing while dormant) and never wake anything.
    WalkInCorroborable,
}

// The outcome of a presence confirmation, so the page knows whether to advance to the trust gate.
public enum ConfirmPresenceOutcome
{
    Confirmed,          // presence recorded (or already was) — reload and show the trust gate
    NotSelfCorrectable, // a host-recorded absence the participant may not overturn here (#3088)
    Unavailable,        // not sealed, window closed, or the act is gone — treat as "nothing to process"
    Failed,             // an unexpected refusal; keep the participant on the gate with a notice
}

// The trust-reflection surface, now the CLOSING FORM (#3144): the event recap stitched from Scheduling,
// a retroactive presence gate (#3155 post-seal self-attest), and the self-only trust edges. Presence is
// settled here first, because trust on a class you were not at is meaningless.
public sealed record TrustReflectionViewModel(
    Guid OccurrenceId,
    string Discipline,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string StudioName,
    string TeacherName,
    int Attendees,
    IReadOnlyList<ReflectionEdgeView> Edges,
    ClosingPresence Presence);

public interface ITrustReflectionClient
{
    // Self-only: the recap + presence state + any pending trust edges for this occurrence, or null when
    // there is nothing to process (not sealed, window closed, or the caller is not a participant of it).
    Task<TrustReflectionViewModel?> GetAsync(Guid selfActor, Guid occurrenceId, CancellationToken cancellationToken);

    // The presence gate's «Так» — records the participant present on the sealed act (self-attest, or a
    // join for a confirmed booker with no part). «Ні» records nothing about presence: it only finishes the reflection.
    Task<ConfirmPresenceOutcome> ConfirmPresenceAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken);

    Task IssueAsync(Guid occurrenceId, Guid selfActor, Guid subject, ActRole edgeKind, TrustSentiment sentiment, CancellationToken cancellationToken);

    // The person answered, whatever the answer: this class is not asked about again (#13699). Safe to repeat.
    Task FinishAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken);

    // «Зараховано» (D20-T9): what this class gave the person — only what changed; empty means the sheet just closes.
    Task<ClassCreditView> GetCreditAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken);
}

public sealed record CreditedBadgeView(string Name, string? Description);

public sealed record CreditedStepView(string PlanTitle, int Done, int Total);

public sealed record ClassCreditView(int? StreakWeeks, IReadOnlyList<CreditedBadgeView> Badges, IReadOnlyList<CreditedStepView>? Steps = null)
{
    public static ClassCreditView None { get; } = new(null, []);

    public IReadOnlyList<CreditedStepView> StepList => Steps ?? [];

    public bool IsEmpty => StreakWeeks is null && Badges.Count == 0 && StepList.Count == 0;
}

public sealed class TrustReflectionClient : ITrustReflectionClient
{
    // Trust-ledger weight config version — pinned the same way the demo seeders pin it (D3/DEC-027
    // forward-only weighting); real config selection is out of scope here (#1098).
    private const string WeightVersion = "neutral-v1";

    // Each operation resolves its handlers/repositories from a fresh DI child scope instead of
    // constructor-injecting them, so overlapping calls from a page and its children never share (and
    // race on) the one circuit-scoped DbContext — the hazard behind #2453/#3396. The closing form runs
    // on the same circuit as the feed that leads into it. See ADR-0014, #3461.
    // IEventDetailClient (#3139) stays constructor-injected: it is itself scope-isolated, so holding it
    // carries no circuit-lifetime dependency.
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventDetailClient _events;

    public TrustReflectionClient(IServiceScopeFactory scopeFactory, IEventDetailClient events)
    {
        _scopeFactory = scopeFactory;
        _events = events;
    }

    // THE TENANT COMES FROM THE ACT, NOT FROM THE PERSON (#2595).
    //
    // This used to take a `tenantId` read off the caller's claims — and a student has none. A student is
    // a PLATFORM user (FlowOSUser.CreatePlatformUser leaves TenantId null) because a person is not owned
    // by a studio (anti-capture, Article II). So the page demanded, as a precondition, the one thing the
    // domain guarantees a student will never have: it bailed before calling this client, rendered
    // «Нічого обробляти», and the only surface where a human enters a trust signal was unreachable by
    // every human it was written for. It had never been opened.
    //
    // Presence, not tenancy, is what authorises a reflection: the aggregate refuses an edge to anyone who
    // was not PRESENT in the act. That check is untouched.
    // Takes the repository rather than reaching for a field: every caller has already opened its own
    // scope, and resolving a second one here would put this read on a different DbContext from the
    // occurrence load that immediately follows it.
    private static async Task<TenantId?> TenantOfAsync(
        IActOccurrenceRepository occurrences, Guid occurrenceId, CancellationToken cancellationToken)
        => await occurrences
            .FindTenantOfAsync(new ActOccurrenceId(occurrenceId), cancellationToken)
            .ConfigureAwait(false);

    public async Task<TrustReflectionViewModel?> GetAsync(Guid selfActor, Guid occurrenceId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var occurrences = scope.ServiceProvider.GetRequiredService<IActOccurrenceRepository>();

        if (await TenantOfAsync(occurrences, occurrenceId, cancellationToken).ConfigureAwait(false) is not { } tenant)
            return null;

        var occurrence = await occurrences.FindAsync(new ActOccurrenceId(occurrenceId), tenant, cancellationToken).ConfigureAwait(false);
        if (occurrence is null || occurrence.Status != OccurrenceStatus.Sealed)
            return null;

        // The window is the aggregate's own ReflectionWindow (48h from ExpectedEndAt) — the same instant
        // SelfAttestAfterSeal enforces. Read here only to decide whether to render the form at all; the
        // aggregate remains the authority and throws act.reflection_window_closed if it is crossed.
        var now = DateTimeOffset.UtcNow;
        if (!occurrence.IsReflectionWindowOpen(now))
            return null;

        var self = TrustSubjectRef.From(new PlatformActorId(selfActor));
        if (occurrence.HasFinishedReflection(self))
            return null;

        var myPart = occurrence.Parts.FirstOrDefault(p => p.Subject == self);

        ClosingPresence presence;
        if (myPart is not null)
        {
            // Checked BEFORE the plain Present case: a host-marked walk-in is already Present, but its
            // edges stay dormant until corroborated (#4068) — routing it to Settled would show an empty
            // trust step and never offer the door that wakes them. IsWalkInCorroborableBy mirrors the
            // aggregate's own CorroborateWalkInAfterSeal guard one-for-one, so this never offers a door
            // the aggregate would then refuse.
            if (occurrence.IsWalkInCorroborableBy(self, now))
                presence = ClosingPresence.WalkInCorroborable;
            else if (myPart.Fulfilment == PartFulfilment.Present)
                presence = ClosingPresence.Settled;
            else if (myPart.Fulfilment == PartFulfilment.NotFulfilled
                     && myPart.NonFulfilmentSource == NonFulfilmentSource.Timeout)
                presence = ClosingPresence.SelfAttestable;
            else
                // A host-recorded absence (the host's word, final) or the participant's own declared
                // absence — settled, and not theirs to reopen on this surface (spec §Presence).
                return null;
        }
        else
        {
            if (!await HasConfirmedBookingAsync(scope.ServiceProvider, tenant, occurrence.SlotId, selfActor, cancellationToken).ConfigureAwait(false))
                return null; // no part and no confirmed booking — not a participant of this act
            presence = ClosingPresence.Joinable;
        }

        // #6849 — trust changes only for an event that ended AND had participants. Nobody else Present means
        // nothing to evaluate whatever this person's own presence state is: the page is the plain
        // «nothing to process» one, never a trust step with no rows (an old link or a typed URL reaches here).
        if (!occurrence.HasPresentCoParticipantOf(self))
            return null;

        var recap = await _events.GetAsync(occurrence.SlotId.Value, cancellationToken).ConfigureAwait(false);
        var teacherName = recap?.InstructorDisplayName ?? string.Empty;
        var studioName = recap?.StudioName ?? string.Empty;

        // Teacher edge → knowledge & practice; Host edge → conditions & safety; Student edge (a teacher or
        // host reflecting on a participant, #6853) → the participant's own name and «about this person».
        // Teacher rows first (mockup).
        // Empty until presence is settled: the aggregate only yields edges for a PRESENT participant, so a
        // self-attest/join caller sees the presence gate first, then reloads into these once present.
        var pending = occurrence.PendingReflectionEdgesFor(self, now)
            .OrderBy(e => e.EdgeKind switch { ActRole.Teacher => 0, ActRole.Host => 1, _ => 2 })
            .ToList();

        var edges = new List<ReflectionEdgeView>(pending.Count);
        foreach (var e in pending)
            edges.Add(e.EdgeKind switch
            {
                ActRole.Teacher => new ReflectionEdgeView(e.Subject.Opaque, e.EdgeKind, teacherName, AdminText.Get("TrustReflection.EdgeTeacher")),
                ActRole.Student => new ReflectionEdgeView(
                    e.Subject.Opaque, e.EdgeKind,
                    await StudentNameAsync(scope.ServiceProvider, e.Subject.Opaque, cancellationToken).ConfigureAwait(false),
                    AdminText.Get("TrustReflection.EdgeStudent")),
                _ => new ReflectionEdgeView(e.Subject.Opaque, e.EdgeKind, studioName, AdminText.Get("TrustReflection.EdgeHost"), recap?.StudioLogoRef),
            });

        // Present co-participants exist but this person has no edge to give — a student beside only other
        // students, or every edge already signalled: the trust step would be the same empty dead end.
        if (presence == ClosingPresence.Settled && edges.Count == 0)
            return null;

        // THE ACT ANSWERS FOR ITSELF (#2598). Present Student parts, counted off the act — never the
        // slot's booking count. A booking is an intention declared beforehand; a part is what actually
        // happened. The teacher and the studio are named in their own rows, so they are not attendees here.
        var studentsPresent = occurrence.Parts.Count(p =>
            p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present);

        return new TrustReflectionViewModel(
            occurrence.Id.Value,
            recap?.Title ?? string.Empty,
            recap?.StartUtc ?? occurrence.SealedAt ?? occurrence.ExpectedEndAt,
            recap?.EndUtc ?? occurrence.SealedAt ?? occurrence.ExpectedEndAt,
            studioName,
            teacherName,
            studentsPresent,
            edges,
            presence);
    }

    private static async Task<string> StudentNameAsync(IServiceProvider sp, Guid subject, CancellationToken cancellationToken)
    {
        var profile = await sp.GetRequiredService<IStudentClient>()
            .GetOwnProfileAsync(new PlatformActorId(subject), cancellationToken).ConfigureAwait(false);
        return profile?.DisplayName ?? string.Empty;
    }

    public async Task<ClassCreditView> GetCreditAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var self = new PlatformActorId(selfActor);

        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(self, cancellationToken).ConfigureAwait(false);
        var credit = await sp.GetRequiredService<GetClassCreditQueryHandler>()
            .HandleAsync(new GetClassCreditQuery(self, [.. clients.Select(c => c.Id.Value)], occurrenceId), cancellationToken).ConfigureAwait(false);

        var subjects = new List<EnrollmentSubject> { EnrollmentSubject.OfActor(self) };
        subjects.AddRange(clients.Select(c => EnrollmentSubject.OfClient(c.Id.Value)));
        var steps = await sp.GetRequiredService<GetClassStepCreditQueryHandler>()
            .HandleAsync(new GetClassStepCreditQuery(self, subjects, occurrenceId), cancellationToken).ConfigureAwait(false);

        var view = new ClassCreditView(
            credit.StreakWeeks,
            [.. credit.Badges.Select(b => new CreditedBadgeView(b.Name, b.Description))],
            [.. steps.Select(s => new CreditedStepView(s.PlanTitle, s.Done, s.Total))]);
        return view.IsEmpty ? ClassCreditView.None : view;
    }

    public async Task<ConfirmPresenceOutcome> ConfirmPresenceAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var occurrences = sp.GetRequiredService<IActOccurrenceRepository>();

        if (await TenantOfAsync(occurrences, occurrenceId, cancellationToken).ConfigureAwait(false) is not { } tenant)
            return ConfirmPresenceOutcome.Unavailable;

        var occurrence = await occurrences.FindAsync(new ActOccurrenceId(occurrenceId), tenant, cancellationToken).ConfigureAwait(false);
        if (occurrence is null)
            return ConfirmPresenceOutcome.Unavailable;

        var self = TrustSubjectRef.From(new PlatformActorId(selfActor));
        var occurrenceIdValue = new ActOccurrenceId(occurrenceId);
        var hasPart = occurrence.Parts.Any(p => p.Subject == self);
        var now = DateTimeOffset.UtcNow;

        try
        {
            if (occurrence.IsWalkInCorroborableBy(self, now))
            {
                // #4068 — checked first: a walk-in already holds a part (hasPart is true), but its
                // corroboration is a distinct domain action from SelfAttestAfterSeal (which only raises a
                // Timeout-recorded NotFulfilled — a Present part throws act.already_present there).
                var result = await sp.GetRequiredService<CorroborateWalkInAfterSealHandler>().HandleAsync(
                    new CorroborateWalkInAfterSealCommand(tenant, occurrenceIdValue, self), cancellationToken).ConfigureAwait(false);

                // #6366 — the ledger edges the seal withheld from this sleeping walk-in, released by their own «Так».
                await TrustEligibilityLedgerComposer.ComposeAsync(sp, tenant, result.RaisedEligibilities, cancellationToken)
                    .ConfigureAwait(false);
            }
            else if (hasPart)
            {
                var result = await sp.GetRequiredService<SelfAttestAfterSealHandler>().HandleAsync(
                    new SelfAttestAfterSealCommand(tenant, occurrenceIdValue, self), cancellationToken).ConfigureAwait(false);

                // #4378 — the participant's own «Так» is the participant-initiated request this ledger
                // append requires (inv 3); same scope as the self-attest it follows.
                await TrustEligibilityLedgerComposer.ComposeAsync(sp, tenant, result.RaisedEligibilities, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                // The aggregate stands up a Present part on this subject's word, trusting the composing
                // layer verified the booking — so verify it, and refuse if it is not there.
                if (!await HasConfirmedBookingAsync(sp, tenant, occurrence.SlotId, selfActor, cancellationToken).ConfigureAwait(false))
                    return ConfirmPresenceOutcome.Failed;
                var result = await sp.GetRequiredService<JoinBySelfAttestHandler>().HandleAsync(
                    new JoinBySelfAttestCommand(tenant, occurrenceIdValue, self), cancellationToken).ConfigureAwait(false);

                // #4378 — same rationale as the self-attest branch above.
                await TrustEligibilityLedgerComposer.ComposeAsync(sp, tenant, result.RaisedEligibilities, cancellationToken)
                    .ConfigureAwait(false);
            }

            return ConfirmPresenceOutcome.Confirmed;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // #3165 — map EVERY domain-error code the self-attest/join handlers raise, including one added
            // to the aggregate LATER: the previous per-code arms would have let a new code leak uncaught
            // (the reverse of the widening-a-handler trap). IsDomainErrorCode is pattern-based (a dot, no
            // spaces), so a genuine non-domain InvalidOperationException — a real bug — still propagates.
            return MapConfirmOutcome(ex.Message);
        }
    }

    // The domain-code → outcome mapping, kept pure and TOTAL so an unrecognised code is a handled Failed,
    // never an escape. Extracted from ConfirmPresenceAsync's catch so the rest-arm is unit-testable with a
    // code the aggregate does not raise today (#3165).
    internal static ConfirmPresenceOutcome MapConfirmOutcome(string code) => code switch
    {
        // Idempotent: the presence — or, for a walk-in, the corroboration (#4068) — we wanted recorded
        // already is. A second corroborate attempt raises this once Evidence has already flipped to
        // Corroborated (IsUncorroboratedHostMarkedWalkIn is then false), which is a race, not a refusal.
        "act.already_present" or "act.part_already_exists" or "act.not_uncorroborated_host_marked_walkin"
            => ConfirmPresenceOutcome.Confirmed,
        // The host's word — not the participant's to overturn here.
        "act.non_fulfilment_not_self_correctable" => ConfirmPresenceOutcome.NotSelfCorrectable,
        // Nothing to process: not sealed, window closed, or the act/part is gone.
        "act.reflection_window_closed" or "act.occurrence_not_sealed"
            or "act.occurrence_not_found" or "act.no_expected_part_for_subject" => ConfirmPresenceOutcome.Unavailable,
        // The rest-arm: any other domain refusal — e.g. a guard added to the aggregate after this was
        // written — surfaces as a handled failure instead of an uncaught exception.
        _ => ConfirmPresenceOutcome.Failed,
    };

    // Does this actor hold a CONFIRMED booking for the slot? A Client-subject booking carries a CRM ClientId, so
    // the actor is resolved to their client in this tenant first — a student who booked is invisible on the
    // slot's booking rows until that hop is made (booking-clientid-is-crm-client-id). A booking of a practitioner's
    // class in a rented hall (#7480) carries the actor itself under this tenant, so it is matched by subject and
    // never reaches b.ClientId, which throws for it.
    internal static async Task<bool> HasConfirmedBookingAsync(
        IServiceProvider sp, TenantId tenant, SlotId slotId, Guid selfActor, CancellationToken cancellationToken)
    {
        var clients = sp.GetRequiredService<IClientRepository>();
        var slotBookings = sp.GetRequiredService<GetSlotBookingsQueryHandler>();

        var bookings = await slotBookings.HandleAsync(
            new GetSlotBookingsQuery(tenant, new BookingSlotId(slotId.Value)), cancellationToken).ConfigureAwait(false);
        var confirmed = BookingStatus.Confirmed.ToString();

        if (bookings.Any(b => b.SubjectKind == BookingSubjectKind.PlatformActor && b.SubjectId == selfActor && b.Status == confirmed))
            return true;

        var client = await clients.FindByLinkedActorAsync(tenant, new PlatformActorId(selfActor), cancellationToken).ConfigureAwait(false);
        if (client is null)
            return false;

        return bookings.Any(b => b.SubjectKind == BookingSubjectKind.Client && b.ClientId == client.Id.Value && b.Status == confirmed);
    }

    public async Task IssueAsync(Guid occurrenceId, Guid selfActor, Guid subject, ActRole edgeKind, TrustSentiment sentiment, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        if (await TenantOfAsync(sp.GetRequiredService<IActOccurrenceRepository>(), occurrenceId, cancellationToken).ConfigureAwait(false) is not { } tenant)
            return;

        await sp.GetRequiredService<IssueTrustSignalHandler>().HandleAsync(
            new IssueTrustSignalCommand(
                tenant,
                new ActOccurrenceId(occurrenceId),
                TrustSubjectRef.From(new PlatformActorId(selfActor)),
                TrustSubjectRef.From(new PlatformActorId(subject)),
                edgeKind,
                sentiment),
            cancellationToken).ConfigureAwait(false);

        // Same scope as the signal it mirrors: the two are one operation, and the ledger append reads
        // state the signal above may just have written.
        await AppendToTrustLedgerAsync(sp, selfActor, subject, edgeKind, sentiment, cancellationToken).ConfigureAwait(false);
    }

    public async Task FinishAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var occurrences = sp.GetRequiredService<IActOccurrenceRepository>();

        if (await TenantOfAsync(occurrences, occurrenceId, cancellationToken).ConfigureAwait(false) is not { } tenant)
            return;

        var id = new ActOccurrenceId(occurrenceId);
        var self = TrustSubjectRef.From(new PlatformActorId(selfActor));
        var occurrence = await occurrences.FindAsync(id, tenant, cancellationToken).ConfigureAwait(false);
        if (occurrence is null)
            return;

        // The aggregate takes this subject's word, so somebody with neither a part nor a booking is stopped here.
        if (occurrence.Parts.All(p => p.Subject != self)
            && !await HasConfirmedBookingAsync(sp, tenant, occurrence.SlotId, selfActor, cancellationToken).ConfigureAwait(false))
            return;

        await sp.GetRequiredService<FinishReflectionHandler>()
            .HandleAsync(new FinishReflectionCommand(tenant, id, self), cancellationToken).ConfigureAwait(false);
    }

    // Interim direct-call wiring (AGENTS.md #1904): mirrors the attendance signal above into the
    // recipient's trust ledger. The reason is no longer "there is no dispatcher" — #2544 shipped the
    // outbox and it delivers every module's events. What is missing is a CONSUMER: no
    // IOutboxEventHandler is registered for TrustSignalIssued (36 consumers in Program.cs, none on this
    // event, measured 2026-08-13), so the drainer marks it handled-with-no-subscriber and the Web layer
    // still composes the two modules directly. Replacing this with a handler is the actual migration.
    //
    // BOTH directions move the ledger since DEC-078 (#2743): all four reflection act types are priced
    // symmetrically at ±1. Before that ruling only the Strengthened pair was configured, so a Weakened
    // signal hit the handler's governed-config guard and was swallowed below — which meant a reflection
    // could move a balance only UPWARD. "Awaiting a governance ruling" had quietly become a ruling of 0.
    //
    // The catch below stays: LateCancellation/NoShow/ModuleAbandonedWithoutNotice are still unconfigured
    // by design, and this client must never crash a circuit over a withheld price — the attendance signal
    // is recorded either way and is the source of truth for "was my reflection saved" (#2723).
    private static async Task AppendToTrustLedgerAsync(
        IServiceProvider sp, Guid selfActor, Guid subject, ActRole edgeKind, TrustSentiment sentiment, CancellationToken cancellationToken)
    {
        // The ledger prices only a Teacher (knowledge) and a Host (space) edge (DEC-041, DEC-078). A teacher or host reflecting on a PARTICIPANT is an edge of kind Student: it has no ledger
        // dimension, so nothing is mirrored and the attendance signal is the whole record. This used to throw AFTER that signal was written, which the page showed as «не вдалося зберегти»
        // while the signal stood (#9482).
        if (TryResolveActType(edgeKind, sentiment) is not { } actType)
            return;

        var subjectActorId = new PlatformActorId(subject);

        if (await sp.GetRequiredService<GetTrustLedgerHandler>().HandleAsync(new GetTrustLedgerQuery(subjectActorId), cancellationToken).ConfigureAwait(false) is null)
            await sp.GetRequiredService<OpenTrustLedgerHandler>().HandleAsync(new OpenTrustLedgerCommand(subjectActorId), cancellationToken).ConfigureAwait(false);

        var signallerRef = PractitionerTrustSubjectRef.From(new PlatformActorId(selfActor));
        var subjectRef = PractitionerTrustSubjectRef.From(subjectActorId);
        var practitionerEdgeKind = edgeKind == ActRole.Teacher ? TrustEdgeKind.Knowledge : TrustEdgeKind.Space;
        var practitionerRole = edgeKind == ActRole.Teacher ? PractitionerActRole.Teacher : PractitionerActRole.Host;

        try
        {
            await sp.GetRequiredService<AppendActEntryHandler>().HandleAsync(
                new AppendActEntryCommand(
                    subjectActorId,
                    actType,
                    signallerRef,
                    [signallerRef, subjectRef],
                    new WeightConfigVersion(WeightVersion),
                    Role: practitionerRole,
                    EdgeKind: practitionerEdgeKind),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == "trust.weight_not_configured_for_act")
        {
            // Sanctioned withhold — see method comment above.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // Any OTHER domain refusal on this mirrored append (e.g. a not-yet-opened ledger racing a
            // concurrent open) must not crash the circuit — the attendance signal above already
            // succeeded and is the source of truth for "was my reflection saved" (#2723).
        }
    }

    private static TrustActType? TryResolveActType(ActRole edgeKind, TrustSentiment sentiment) =>
        (edgeKind, sentiment) switch
        {
            (ActRole.Teacher, TrustSentiment.Strengthened) => TrustActType.KnowledgeStrengthened,
            (ActRole.Teacher, TrustSentiment.Weakened) => TrustActType.KnowledgeWeakened,
            (ActRole.Host, TrustSentiment.Strengthened) => TrustActType.SpaceStrengthened,
            (ActRole.Host, TrustSentiment.Weakened) => TrustActType.SpaceWeakened,
            _ => null,
        };
}
