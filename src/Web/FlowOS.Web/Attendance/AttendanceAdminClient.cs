// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using BookingSubjectKind = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using FlowOS.Web.People;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Attendance;

public interface IAttendanceAdminClient
{
    // #2276 — the host-initiated ActOccurrence Open trigger (mirrors DEC-059's host-initiated Seal
    // trigger). Resolves the slot's Discipline (#2093) via Scheduling and denormalizes it onto the
    // new occurrence. Idempotent-safe: an already-open occurrence returns AlreadyOpen, not an error.
    // #2278 — also pre-populates the roster: a hired teacher distinct from the host, and every
    // confirmed, platform-linked booking, as Pending parts.
    //
    // DEC-147 (#6362), DEC-458 (#14053) — refused (act.not_conductor) for anyone but the class's teacher and a
    // Host of the studio. `openedByActorId` is the person pressing the key; the host's part is laid Present only
    // when that person is a Host and nobody else leads the class.
    Task<OpenOccurrenceResult> OpenOccurrenceForSlotAsync(Guid tenantId, Guid slotId, Guid openedByActorId, CancellationToken cancellationToken);

    // #2277 — the host-initiated Seal trigger (DEC-059 variant C, entry point 1). Resolves the slot's
    // occurrence and seals it; friendly results for every non-success case instead of a raw exception.
    Task<SealOccurrenceResult> SealOccurrenceForSlotAsync(Guid? tenantId, Guid slotId, Guid sealedByActorId, CancellationToken cancellationToken);

    // DEC-147 (#6362), DEC-458 (#14053) — may this person conduct the class: its teacher at the start, or any
    // Host of the studio. The surface asks it to OFFER «Провести заняття»;
    // every conduct method below asks it again before acting, so the key's absence is never the gate.
    Task<bool> MayConductAsync(Guid? tenantId, Guid slotId, Guid actorId, CancellationToken cancellationToken);

    // DEC-458 — whether this person acts on the class as a Host of its studio: the claim a conduct command carries. One answer for every client.
    Task<bool> ActsAsHostAsync(Guid tenantId, Guid slotId, Guid actorId, CancellationToken cancellationToken);

    // #2278 — the roster-confirm surface (ClassConductSheet): host/teacher/student rows joined from
    // the occurrence's parts, booking roster, and instructor/client display names.
    // D52-X59 — `viewerActorId` is the person looking at «Хто прийшов»: given, two rows with one name carry the phone tail by THAT viewer's phone rule (HostPhoneRule); null (a payment
    // read that draws no names) marks nothing and reads no phone.
    Task<RosterDto> GetRosterForSlotAsync(Guid? tenantId, Guid slotId, CancellationToken cancellationToken, Guid? viewerActorId = null);

    // #6460 — the checkout picker's batch roster-state check: which of these occurrences are Sealed (a
    // dead end — a sealed roster refuses any retroactive attach) versus never opened at all (a slot absent
    // from the result). Deliberately NOT GetRosterForSlotAsync run in a loop: that composes CRM/walk-in
    // detail this check does not need, and — for a Sealed occurrence — also drains the trust-eligibility
    // ledger as a side effect (see GetRosterForSlotAsync), which a picker rendering candidates must not
    // trigger once per candidate on every page load.
    Task<IReadOnlyDictionary<Guid, OccurrenceStatus>> GetOccurrenceStatusesForSlotsAsync(
        Guid? tenantId, IReadOnlyCollection<Guid> slotIds, CancellationToken cancellationToken);

    Task<RosterActionResult> RecordStudentPresentAsync(Guid? tenantId, Guid occurrenceId, Guid studentActorId, Guid recordedByActorId, CancellationToken cancellationToken);
    Task<RosterActionResult> RecordTeacherPresentAsync(Guid? tenantId, Guid occurrenceId, Guid teacherActorId, Guid recordedByActorId, CancellationToken cancellationToken);

    // #7351 (D14-T5) — «Усі прийшли»: every student still waiting for an answer is marked present in one transaction. Only the conductor may (act.not_conductor);
    // zero marked is an answer, not an error, so pressing the key twice is safe.
    Task<MarkAllPresentResult> MarkAllStudentsPresentAsync(Guid? tenantId, Guid occurrenceId, Guid recordedByActorId, CancellationToken cancellationToken);

    // #8237 — the viewer's OWN part (the host's, when the clock or the teacher opened the class and so laid it Pending): «I was there» / «I was not». Self-attestation, never the host
    // ruling on themselves; authorization is having an expected part in the occurrence, not a tenant claim (#2595).
    Task<RosterActionResult> ConfirmOwnPresenceAsync(Guid? tenantId, Guid occurrenceId, Guid actorId, CancellationToken cancellationToken);
    Task<RosterActionResult> DeclineOwnPresenceAsync(Guid? tenantId, Guid occurrenceId, Guid actorId, CancellationToken cancellationToken);
    Task<RosterActionResult> RecordPartNotFulfilledAsync(Guid? tenantId, Guid occurrenceId, ActRole role, Guid? subjectActorId, DateTimeOffset scheduledStartUtc, Guid recordedByActorId, CancellationToken cancellationToken);

    // #3932 (#3241 slice c) — a person who came WITHOUT a booking. The same RecordStudentPresentCommand as
    // a booked student, differing only in CommitKind: the walk-in-ness is a property of how the presence was
    // committed, not a separate operation. Kept as its own method rather than a CommitKind parameter on
    // RecordStudentPresentAsync so the roster's «Присутність» key cannot pass WalkIn by accident.
    Task<RosterActionResult> AddWalkInAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid recordedByActorId, CancellationToken cancellationToken);

    // Hard-delete, walk-in-only, pre-seal (act.only_walk_in_removable). A walk-in that is not removable — self-attested,
    // or asked to pay (DEC-148) — is retracted via RetractPresenceAsync instead, never removed.
    Task<RosterActionResult> RemoveWalkInAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid removedByActorId, CancellationToken cancellationToken);

    // #6362 — «Не з'явився» on a row already PRESENT: the conductor rules it NotFulfilled in place
    // (HostResolvePresence). Not RecordPartNotFulfilledAsync: that converts only a Pending placeholder and otherwise
    // LAYS A SECOND part, so on a Present row it would leave the person both present and absent. A person who had
    // confirmed with their own code keeps that word on the part, and the contradiction is raised (PresenceDisputed).
    Task<RosterActionResult> RetractPresenceAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid ruledByActorId, CancellationToken cancellationToken);

    // DEC-390 (#9161) — the corrections of a SEALED roster, inside the 48-hour window and only for a person whose trust has not moved. The conductor
    // may, and so may a host of the studio (the owner's own answer, 2026-10-30). The person is told by letter, here and only here: marking people
    // before the close is never announced. No flag is read here — the surface that offers these keys is behind Release.Attendance.SealedRosterCorrection.
    Task<RosterActionResult> RemoveWalkInAfterSealAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid byActorId, CancellationToken cancellationToken);
    // membershipId — the membership the person's visit is to be drawn from, resolved by a caller that has it (the phone door, #6398); the picker's add carries none, as the open roster's does.
    Task<RosterActionResult> AddWalkInAfterSealAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid byActorId, CancellationToken cancellationToken, Guid? membershipId = null);
    Task<RosterActionResult> CorrectPresenceAfterSealAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, bool present, Guid byActorId, CancellationToken cancellationToken);

    // #6365 — a visitor who gives no personal data at all: no phone, no account, not even a name. Creates
    // a tenant-local, contact-less CRM client (CrmAdminClient.CreateAnonymousVisitorAsync) and attaches it
    // as a walk-in via DEC-057's surrogate TrustSubjectRef.From(TenantId, ClientId) — the same suppressed-
    // trust path an unlinked walk-in already takes, since this client can never carry a LinkedActorId.
    // Two module writes (CRM then Attendance), not one transaction: consistent with the existing
    // create-new-person picker (#6245), which also creates its Client and attaches it as separate steps.
    Task<AnonymousVisitorResult> AddAnonymousVisitorWalkInAsync(Guid tenantId, Guid occurrenceId, string? displayLabel, Guid recordedByActorId, CancellationToken cancellationToken);

    // Candidates for the add-walk-in picker: the tenant's CRM clients that carry a platform identity, are
    // not erased, and do not already hold a row on this roster. Excluding the first two is not a filter for
    // tidiness — a person with no LinkedActorId cannot be a TrustSubjectRef at all (DEC-057's surrogate is
    // undelivered), so offering them would build a picker whose every tap fails.
    Task<IReadOnlyList<WalkInCandidateDto>> SearchWalkInCandidatesAsync(Guid tenantId, string searchTerm, IReadOnlyCollection<Guid> excludeActorIds, CancellationToken cancellationToken);
}

// Each operation resolves its handlers from a fresh DI child scope instead of constructor-injecting
// them, so overlapping calls never share (and race on) the one circuit-scoped DbContext — the hazard
// behind #2453/#3396. EventDetail.razor already @injects the migrated IEventDetailClient (#3139)
// alongside this client, so the pane's two halves ran against the same circuit DbContext until this
// one was isolated too. See ADR-0014, #3458.
// IBookingAdminClient (#3146) and ICrmAdminClient (#2168) stay constructor-injected: both are
// themselves scope-isolated, so holding them carries no circuit-lifetime dependency.
public sealed class AttendanceAdminClient : IAttendanceAdminClient
{
    // #3932 — the walk-in candidate picker. The exclusions (erased, no platform identity, already on this
    // roster) are applied AFTER the CRM search, which cannot express them, so SearchWalkInCandidatesAsync
    // pages until it has CandidateLimit survivors rather than filtering one page. MaxCandidatePages bounds
    // that loop: a term matching a very large client book must not walk the whole table for eight names.
    private const int CandidatePageSize = 40;
    private const int CandidateLimit = 8;
    private const int MaxCandidatePages = 5;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IBookingAdminClient _bookingClient;
    private readonly ICrmAdminClient _crmClient;
    private readonly ILogger<AttendanceAdminClient> _logger;

    public AttendanceAdminClient(
        IServiceScopeFactory scopeFactory,
        IBookingAdminClient bookingClient,
        ICrmAdminClient crmClient,
        ILogger<AttendanceAdminClient> logger)
    {
        _scopeFactory = scopeFactory;
        _bookingClient = bookingClient;
        _crmClient = crmClient;
        _logger = logger;
    }

    public async Task<OpenOccurrenceResult> OpenOccurrenceForSlotAsync(
        Guid tenantId, Guid slotId, Guid openedByActorId, CancellationToken cancellationToken)
    {
        // One scope for the whole operation: the slot read and the Open command are sequential steps of
        // a single host action, and nothing else on the circuit shares this DbContext.
        await using var scope = _scopeFactory.CreateAsyncScope();
        var eventDetail = scope.ServiceProvider.GetRequiredService<GetEventDetailHandler>();
        var openOccurrence = scope.ServiceProvider.GetRequiredService<OpenActOccurrenceHandler>();

        var detail = await eventDetail
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null)
            return OpenOccurrenceResult.SlotNotFound();

        var tenant = new TenantId(tenantId);
        var openedBy = new PlatformActorId(openedByActorId);
        var hosts = scope.ServiceProvider.GetRequiredService<ITenantHostResolver>();

        // DEC-147 (#6362) — the class's teacher at the start conducts it. The conduct key appears only from
        // StartUtc, so the teacher read here IS the teacher at the start. No teacher with a platform account
        // → nobody is named. A Host of the studio conducts either way.
        var conductor = detail.InstructorActorId;
        var conduct = await ConductOfAsync(scope.ServiceProvider, tenant, slotId, conductor, openedBy, cancellationToken).ConfigureAwait(false);
        if (!conduct.May)
            return OpenOccurrenceResult.Refused("act.not_conductor");

        // The host's part is the HOST's, never the opener's: a teacher opening the roster is not the host, and
        // anchoring the host part on them would hand them the studio's Space edges. A host opening it is in
        // the room by that act (Open lays the part Present); a teacher opening it proves nothing about the
        // host, whose part rests Pending exactly as a clock-opened one does (OpenOnSchedule, #3142).
        var openerIsHost = conduct.AsHost;
        var host = openerIsHost ? openedBy : await hosts.ResolveHostActorAsync(tenant, cancellationToken).ConfigureAwait(false);
        if (host is null)
            return OpenOccurrenceResult.Refused("act.no_host_to_anchor");
        var hostSubject = TrustSubjectRef.From(host.Value);

        // A named hired teacher distinct from the host is expected separately; a host teaching their
        // own class already holds the Host part laid by Open().
        TrustSubjectRef? expectedTeacher = conductor is { } instructorActorId && instructorActorId != host.Value.Value
            ? TrustSubjectRef.From(new PlatformActorId(instructorActorId))
            : null;

        // Only the LINKED half can be expected as a part — an unlinked client has no TrustSubjectRef to
        // expect (DEC-057). They are named on the roster instead (#3126), never laid as a part here.
        var (roster, _) = await ResolveConfirmedStudentsAsync(new TenantId(tenantId), slotId, cancellationToken).ConfigureAwait(false);
        var expectedStudents = roster
            .Select(r => SubjectOf(tenant, r.ActorId, r.ClientId, r.IsChild))
            .Where(s => s != hostSubject && s != expectedTeacher)
            .Distinct()
            .ToList();

        var onlineJoins = roster
            .Where(r => r.OnlineJoinedAtUtc is not null)
            .GroupBy(r => SubjectOf(tenant, r.ActorId, r.ClientId, r.IsChild))
            .Where(g => expectedStudents.Contains(g.Key))
            .ToDictionary(g => g.Key, g => g.Min(r => r.OnlineJoinedAtUtc!.Value));

        try
        {
            var result = await openOccurrence.HandleAsync(
                // #3087 — the slot's own end time, resolved here because Attendance may not read Scheduling's clock.
                new OpenActOccurrenceCommand(
                    tenant, new SlotId(slotId), hostSubject, detail.EndUtc, detail.Discipline, expectedTeacher, expectedStudents,
                    Conductor: conductor is { } c ? TrustSubjectRef.From(new PlatformActorId(c)) : null,
                    // A Host who opens a class somebody else leads may be doing it from anywhere (#14053): their own part waits for their word.
                    HostPresent: openerIsHost && (conductor is null || conductor == openedBy.Value),
                    OnlineJoins: onlineJoins,
                    PracticedDisciplines: detail.PartDisciplines,
                    AlarmSinceUtc: detail.AlarmSinceUtc),
                cancellationToken).ConfigureAwait(false);

            return OpenOccurrenceResult.Opened(result.OccurrenceId);
        }
        catch (InvalidOperationException ex) when (ex.Message == "act.occurrence_already_open")
        {
            return OpenOccurrenceResult.AlreadyOpen();
        }
        // #2708 — every rejection this method never named. Act throws 17 codes, and each invariant added
        // later is an 18th: without a terminal arm they escape and take the circuit down.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return OpenOccurrenceResult.Refused(ex.Message);
        }
    }

    private static TenantId? Tenant(Guid? id) => id is { } value ? new TenantId(value) : null;

    public async Task<SealOccurrenceResult> SealOccurrenceForSlotAsync(Guid? tenantId, Guid slotId, Guid sealedByActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var findBySlot = scope.ServiceProvider.GetRequiredService<FindOccurrenceBySlotQueryHandler>();
        var sealOccurrence = scope.ServiceProvider.GetRequiredService<SealActOccurrenceHandler>();

        var occurrenceId = await findBySlot
            .HandleAsync(new FindOccurrenceBySlotQuery(Tenant(tenantId), new SlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (occurrenceId is null)
            return SealOccurrenceResult.NotOpen();

        var conduct = await ConductOfOccurrenceAsync(scope.ServiceProvider, Tenant(tenantId), occurrenceId.Value, new PlatformActorId(sealedByActorId), cancellationToken).ConfigureAwait(false);
        if (!conduct.May)
            return SealOccurrenceResult.Refused("act.not_conductor");

        try
        {
            var result = await sealOccurrence.HandleAsync(
                new SealActOccurrenceCommand(
                    Tenant(tenantId), new ActOccurrenceId(occurrenceId.Value),
                    TrustSubjectRef.From(new PlatformActorId(sealedByActorId)), ActingAsHost: conduct.AsHost),
                cancellationToken).ConfigureAwait(false);

            // #4378 — the host's own "Завершити" click is the participant-initiated request this
            // ledger append requires (inv 3); same scope as the seal it follows.
            await TrustEligibilityLedgerComposer.ComposeAsync(scope.ServiceProvider, Tenant(tenantId), result.RaisedEligibilities, cancellationToken)
                .ConfigureAwait(false);

            return SealOccurrenceResult.Sealed();
        }
        catch (InvalidOperationException ex) when (ex.Message == "act.occurrence_already_sealed")
        {
            return SealOccurrenceResult.AlreadySealed();
        }
        catch (InvalidOperationException ex) when (ex.Message == "act.cannot_seal_with_pending_parts")
        {
            return SealOccurrenceResult.HasPendingParts();
        }
        // #2708 — every rejection this method never named. Act throws 17 codes, and each invariant added
        // later is an 18th: without a terminal arm they escape and take the circuit down.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return SealOccurrenceResult.Refused(ex.Message);
        }
    }

    public async Task<bool> MayConductAsync(Guid? tenantId, Guid slotId, Guid actorId, CancellationToken cancellationToken)
        => (await ConductOfSlotAsync(Tenant(tenantId), slotId, new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false)).May;

    public async Task<bool> ActsAsHostAsync(Guid tenantId, Guid slotId, Guid actorId, CancellationToken cancellationToken)
        => (await ConductOfSlotAsync(new TenantId(tenantId), slotId, new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false)).AsHost;

    private async Task<Conduct> ConductOfSlotAsync(TenantId? tenant, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var occurrenceId = await scope.ServiceProvider.GetRequiredService<FindOccurrenceBySlotQueryHandler>()
            .HandleAsync(new FindOccurrenceBySlotQuery(tenant, new SlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (occurrenceId is not null)
            return await ConductOfOccurrenceAsync(scope.ServiceProvider, tenant, occurrenceId.Value, actor, cancellationToken).ConfigureAwait(false);

        // Not opened yet: the conductor it WILL name is the slot's teacher now — the key is offered only from
        // the start, so "now" is the start.
        var detail = await scope.ServiceProvider.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        return detail is null
            ? default
            : await ConductOfAsync(scope.ServiceProvider, tenant, slotId, detail.InstructorActorId, actor, cancellationToken).ConfigureAwait(false);
    }

    // DEC-147, widened by the owner on 2027-01-01 (#14053): a class is conducted by its teacher at the start, and by any Host of its studio beside them.
    private readonly record struct Conduct(bool May, bool AsHost);

    // Who is a Host only Identity can answer: the aggregate holds subjects, not roles, so it is told. A class with no studio has no Host (#12719), and a
    // class a practitioner holds in the studio's hall is theirs (D50-E6, #14063): the hall's Host is none of it, and with no teacher named they conduct it.
    private static async Task<Conduct> ConductOfAsync(
        IServiceProvider sp, TenantId? tenant, Guid slotId, Guid? conductor, PlatformActorId actor, CancellationToken cancellationToken)
    {
        var named = conductor == actor.Value;
        if (tenant is not { } studio)
            return new Conduct(named, false);

        var isHost = await sp.GetRequiredService<ITenantHostResolver>().IsHostOfTenantAsync(studio, actor, cancellationToken).ConfigureAwait(false);
        if (!isHost && conductor is not null)
            return new Conduct(named, false);

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        var practitioner = slot is { Owner.Kind: SlotOwnerKind.Practitioner } ? slot.Owner.Id : (Guid?)null;
        var asHost = isHost && (practitioner is { } owner ? owner == actor.Value : slot is not null || conductor is null);
        return new Conduct(asHost || named || (conductor is null && practitioner == actor.Value), asHost);
    }

    private static async Task<Conduct> ConductOfOccurrenceAsync(
        IServiceProvider sp, TenantId? tenant, Guid occurrenceId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        var occurrence = await sp.GetRequiredService<GetActOccurrenceQueryHandler>()
            .HandleAsync(new GetActOccurrenceQuery(tenant, new ActOccurrenceId(occurrenceId)), cancellationToken).ConfigureAwait(false);
        return occurrence is null
            ? default
            : await ConductOfAsync(sp, tenant, occurrence.SlotId, occurrence.Conductor, actor, cancellationToken).ConfigureAwait(false);
    }

    public async Task<RosterDto> GetRosterForSlotAsync(Guid? tenantId, Guid slotId, CancellationToken cancellationToken, Guid? viewerActorId = null)
    {
        var tenant = Tenant(tenantId);

        // One scope for the three reads this roster is composed of — they are sequential steps of one
        // load, and the point of the isolation is that they do not share the CIRCUIT's DbContext.
        await using var scope = _scopeFactory.CreateAsyncScope();
        var eventDetail = scope.ServiceProvider.GetRequiredService<GetEventDetailHandler>();
        var findBySlot = scope.ServiceProvider.GetRequiredService<FindOccurrenceBySlotQueryHandler>();
        var getOccurrence = scope.ServiceProvider.GetRequiredService<GetActOccurrenceQueryHandler>();

        var detail = await eventDetail.HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail is null)
            return new RosterDto(RosterStateKind.NotOpen, null, [], []);

        var occurrenceId = await findBySlot.HandleAsync(new FindOccurrenceBySlotQuery(tenant, new SlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (occurrenceId is null)
            return new RosterDto(RosterStateKind.NotOpen, null, [], []);

        var occurrence = await getOccurrence.HandleAsync(new GetActOccurrenceQuery(tenant, new ActOccurrenceId(occurrenceId.Value)), cancellationToken).ConfigureAwait(false);
        if (occurrence is null)
            return new RosterDto(RosterStateKind.NotOpen, null, [], []);

        // #4385 — a sealed occurrence's roster reopen is a participant-initiated touch (a host viewing
        // their own studio's roster on a live, authenticated circuit request — never the background
        // OccurrenceTimeoutService seal path), so it is the sanctioned trigger that settles whatever
        // eligibility edges a timeout seal left pending (e.g. a Teacher<->Host edge with no visiting
        // student to raise it). Idempotent and best-effort: a settlement failure must not break the
        // roster read that already succeeded, matching how SealOccurrenceForSlotAsync already treats
        // TrustEligibilityLedgerComposer's own withholds.
        if (occurrence.Status == OccurrenceStatus.Sealed)
        {
            var settle = scope.ServiceProvider.GetRequiredService<SettleTrustLedgerEdgesHandler>();
            var settled = await settle.HandleAsync(
                new SettleTrustLedgerEdgesCommand(tenant, new ActOccurrenceId(occurrenceId.Value)), cancellationToken).ConfigureAwait(false);
            if (settled.RaisedEligibilities.Count > 0)
            {
                await TrustEligibilityLedgerComposer.ComposeAsync(scope.ServiceProvider, tenant, settled.RaisedEligibilities, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        var (students, unlinkedStudents) = await ResolveConfirmedStudentsAsync(tenant, slotId, cancellationToken).ConfigureAwait(false);

        // DEC-147 (#6362) — the host's row carries the host's own subject, name and fulfilment. It used to be a
        // constant «Ви (організатор)», Present: true only while the host was always the one conducting, and the
        // one who opened the roster. A teacher conducting sees the host by name, possibly still Pending; the
        // surface decides between «Ви» and the name by comparing the subject with the viewer.
        var hostPart = occurrence.Parts.FirstOrDefault(p => p.Role == ActRole.Host);
        var hostName = hostPart?.Subject is { } hostActor
            ? (await scope.ServiceProvider.GetRequiredService<IStudentClient>()
                .GetOwnProfileAsync(new PlatformActorId(hostActor), cancellationToken).ConfigureAwait(false))?.DisplayName
            : null;
        var rows = new List<RosterRowDto>
        {
            new(ActRole.Host, hostPart?.Subject, hostName ?? string.Empty, hostPart?.Fulfilment ?? PartFulfilment.Present),
        };

        // The teacher is a row only when the occurrence actually carries a teacher part, and the row's
        // subject is the one the aggregate holds — not one re-derived here from the slot. Open() lays that
        // part for a hired teacher DISTINCT from the host; a host teaching their own class holds the Host
        // part alone, and offering «Присутність» there would call RecordTeacherPresent with the host's own
        // subject, which the aggregate refuses (act.subject_already_holds_role). Ask the occurrence.
        var teacherPart = occurrence.Parts.FirstOrDefault(p => p.Role == ActRole.Teacher);
        string? unlinkedTeacherName = null;
        if (teacherPart is not null)
        {
            rows.Add(new RosterRowDto(
                ActRole.Teacher,
                teacherPart.Subject,
                detail.InstructorDisplayName,
                teacherPart.Fulfilment));
        }
        else if (detail.InstructorActorId is null && !string.IsNullOrEmpty(detail.InstructorDisplayName))
        {
            // A named teacher who has not linked a platform identity (DEC-032) cannot be a trust subject.
            // Name them, don't drop them: silence would read as «this class has no teacher».
            unlinkedTeacherName = detail.InstructorDisplayName;
        }

        foreach (var student in students)
        {
            var part = occurrence.Parts.FirstOrDefault(p => p.Role == ActRole.Student && p.Subject == student.ActorId);
            rows.Add(new RosterRowDto(
                ActRole.Student,
                student.ActorId,
                student.DisplayName,
                part?.Fulfilment ?? PartFulfilment.Pending,
                part?.CommitKind ?? CommitKind.Booked,
                part?.SelfAttested ?? false,
                // #7328 — a walk-in admitted WITH a booking is a booked student whose part is a walk-in part: the row carries the
                // part (the surface keys «Оплата» by it) and the booking (the client pays THAT order, see WalkInPaymentClient).
                part?.PartId ?? default,
                part?.OwnPaymentRequested ?? false,
                part?.OwnPaymentSettled ?? false,
                BookingId: student.BookingId,
                CorrectionLock: part?.CorrectionLock));
        }

        // #3932 — the walk-ins. Every student part the loop above did NOT cover, which is exactly the set of
        // people present without a confirmed booking. This projection built its student rows from bookings
        // alone, so a walk-in part existed in the aggregate and appeared on no screen: #3241's remove
        // operation had nothing to act on even once its handler was registered, and the person the host had
        // just added vanished from the list they added them to.
        // Ask the OCCURRENCE for the subject, then CRM for the name — never the reverse. A client row is not
        // a person (ADR-0016, #2719).
        var bookedActorIds = students.Select(s => s.ActorId).ToHashSet();
        var mergedBookingIds = new HashSet<Guid>();
        var surrogates = new HashSet<Guid>(students.Where(s => s.IsChild).Select(s => s.ActorId));
        foreach (var part in occurrence.Parts.Where(p =>
                     p.Role == ActRole.Student && p.Subject is { } s && !bookedActorIds.Contains(s)))
        {
            var actorId = part.Subject!.Value;
            if (!part.IsPlatformRooted)
                surrogates.Add(actorId);
            // #6365 — DEC-057's surrogate walk-in carries a CRM ClientId as its Subject, never a
            // PlatformActorId: GetClientByActorAsync looks for a client LINKED to that actor and can
            // never match one, so every anonymous visitor rendered as an unresolvable walk-in (found live).
            var client = tenant is not { } studio
                ? null
                : part.IsPlatformRooted
                    ? await _crmClient.GetClientByActorAsync(studio, actorId, cancellationToken).ConfigureAwait(false)
                    : await _crmClient.GetClientAsync(studio, actorId, cancellationToken).ConfigureAwait(false);

            // No CRM record (or an erased one) is not a reason to drop the row: the part is in the
            // aggregate, the body was in the room, and dropping it would take «Прибрати» with it — the host
            // could neither see nor undo what they recorded. Same ruling as #3126's unresolvable booking.
            var displayName = client is null || client.IsErased
                ? tenant is null ? await ProfileNameAsync(scope.ServiceProvider, actorId, cancellationToken).ConfigureAwait(false) : string.Empty
                : $"{client.FirstName} {client.LastName}".Trim();

            if (displayName.Length == 0)
                _logger.LogWarning(
                    "Roster for slot {SlotId}: walk-in part for actor {ActorId} has no resolvable CRM client "
                    + "(missing or erased). Shown as an unnamed walk-in; the host can still remove it.",
                    slotId, actorId);

            // #7328 — a surrogate part (the subject IS the CRM client) whose client also holds a confirmed booking here is ONE
            // person: the row carries the booking, and the booking's own «no account» entry below is dropped so the person
            // is listed once. A platform-rooted part reaching this loop matched no booked student, so it has no booking.
            var bookingId = part.IsPlatformRooted
                ? null
                : WalkInBookingMatch.BookingIdFor(
                    unlinkedStudents.Where(u => u.ClientId is not null && u.BookingId is not null)
                        .Select(u => new ConfirmedSlotBooking(u.BookingId!.Value, u.ClientId!.Value)),
                    actorId);
            if (bookingId is not null)
                mergedBookingIds.Add(bookingId.Value);

            rows.Add(new RosterRowDto(ActRole.Student, actorId, displayName, part.Fulfilment, part.CommitKind, part.SelfAttested,
                part.PartId, part.OwnPaymentRequested, part.OwnPaymentSettled, bookingId, CorrectionLock: part.CorrectionLock));
        }

        // #11449 — host and teacher first, then everyone who is a student here — booked or walk-in — by the name read on the row. The
        // booked students came in booking order and the walk-ins in the occurrence's part order (a split query with no order of its own),
        // so without this the list read in neither the order of a name nor the order of arrival.
        rows =
        [
            .. rows.Where(r => r.Role != ActRole.Student),
            .. rows.Where(r => r.Role == ActRole.Student).ByName(r => r.DisplayName, r => r.ActorId ?? Guid.Empty, r => r.PartId, r => r.BookingId ?? Guid.Empty),
        ];

        if (occurrence.Status == OccurrenceStatus.Sealed)
        {
            var drawn = await scope.ServiceProvider.GetRequiredService<GetDrawnVisitsQueryHandler>()
                .HandleAsync(new GetDrawnVisitsQuery(tenant, [.. rows.Where(r => r.Role == ActRole.Student && r.PartId != default).Select(r => r.PartId)]), cancellationToken)
                .ConfigureAwait(false);
            if (drawn.Count > 0)
                rows = [.. rows.Select(r => drawn.Contains(r.PartId) ? r with { VisitDrawn = true } : r)];
        }

        var state = occurrence.Status == OccurrenceStatus.Sealed ? RosterStateKind.Sealed : RosterStateKind.Open;
        var stillUnlinked = unlinkedStudents
            .Where(u => u.BookingId is not { } b || !mergedBookingIds.Contains(b))
            .ByName(u => u.DisplayName, u => u.BookingId ?? Guid.Empty, u => u.ClientId ?? Guid.Empty)
            .ToList();
        var practitionerInHall = scope.ServiceProvider.GetRequiredService<ActorSlotBooker>().IsActorRouteInHall(detail.Owner, detail.TenantId, detail.Confidential);
        // One call for the whole list: a face is the person's, and a surrogate (CRM-client) subject has none.
        var faces = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Profile.IPersonAvatarClient>()
            .GetManyAsync([.. rows.Where(r => r.ActorId is not null).Select(r => new PlatformActorId(r.ActorId!.Value)).Distinct()], cancellationToken)
            .ConfigureAwait(false);
        var withFaces = rows.Select(r => r.ActorId is { } id && faces.TryGetValue(id, out var face) ? r with { AvatarRef = face } : r).ToList();
        if (viewerActorId is { } viewer && tenant is { } viewerStudio)
            withFaces = await MarkNamesakesAsync(scope.ServiceProvider, viewerStudio, new PlatformActorId(viewer), withFaces, surrogates, cancellationToken).ConfigureAwait(false);

        return new RosterDto(state, occurrence.OccurrenceId, withFaces, stillUnlinked, unlinkedTeacherName, practitionerInHall, occurrence.CorrectionWindowEndsAt);
    }

    // D52-X59/X59a (board AttendNamesakes) — the rows of «Хто прийшов» (the students with a subject, the set the sheet draws) that repeat a name carry the phone tail by the viewer's rule,
    // the same one as the client card's «Подзвонити»: a person's row is read through the space's record LINKED to them, a surrogate walk-in's (DEC-057: its subject IS the CRM client) through
    // that record itself — never passed to the rule as an actor. A person with no record here is judged by the teacher's rule alone, which never reaches past their own consent. Unique
    // names read no phone at all, and a failed read is «номер приховано», never the roster's failure.
    private async Task<List<RosterRowDto>> MarkNamesakesAsync(
        IServiceProvider sp, TenantId tenant, PlatformActorId viewer, List<RosterRowDto> rows, IReadOnlySet<Guid> surrogates, CancellationToken cancellationToken)
    {
        var drawn = rows.Select((r, i) => (r, i)).Where(x => x.r.Role == ActRole.Student && x.r.ActorId is not null).ToList();
        var namesakes = Namesakes.Find([.. drawn.Select(x => x.r.DisplayName)]);
        if (namesakes.Count == 0)
            return rows;

        var release = sp.GetRequiredService<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();
        var marked = rows.ToList();
        foreach (var at in namesakes)
        {
            var (row, index) = drawn[at];
            var subject = row.ActorId!.Value;
            string? tail = null;
            try
            {
                var surrogate = surrogates.Contains(subject);
                var client = surrogate
                    ? await _crmClient.GetClientAsync(tenant, subject, cancellationToken).ConfigureAwait(false)
                    : await _crmClient.GetClientByActorAsync(tenant, subject, cancellationToken).ConfigureAwait(false);
                var phone = client switch
                {
                    { IsErased: true } => null,
                    { } record => await HostPhoneRule.ForViewerAsync(sp, release, tenant, record, viewer, cancellationToken).ConfigureAwait(false),
                    null when !surrogate => await HostPhoneRule.TeacherAsync(sp, viewer, new PlatformActorId(subject), cancellationToken).ConfigureAwait(false),
                    null => null,
                };
                tail = phone is null ? null : FlowOS.Web.Account.PhoneClaimMasks.Tail(phone);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Roster namesake tail for a row of tenant {TenantId} could not be read; shown as «номер приховано».", tenant.Value);
            }

            marked[index] = row with { Namesake = new NamesakeMark(tail) };
        }

        return marked;
    }

    public async Task<IReadOnlyDictionary<Guid, OccurrenceStatus>> GetOccurrenceStatusesForSlotsAsync(
        Guid? tenantId, IReadOnlyCollection<Guid> slotIds, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetOccurrenceStatusesBySlotIdsQueryHandler>();
        return await handler.HandleAsync(
            new GetOccurrenceStatusesBySlotIdsQuery(Tenant(tenantId), slotIds.Select(id => new SlotId(id)).ToList()),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<RosterActionResult> RecordStudentPresentAsync(
        Guid? tenantId, Guid occurrenceId, Guid studentActorId, Guid recordedByActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var conduct = await ConductOfOccurrenceAsync(scope.ServiceProvider, Tenant(tenantId), occurrenceId, new PlatformActorId(recordedByActorId), cancellationToken).ConfigureAwait(false);
        if (!conduct.May)
            return RosterActionResult.Failed("act.not_conductor");
        var recordStudentPresent = scope.ServiceProvider.GetRequiredService<RecordStudentPresentHandler>();

        var subject = tenantId is { } space
            ? await ResolveWalkInSubjectAsync(scope.ServiceProvider, new TenantId(space), occurrenceId, studentActorId, cancellationToken).ConfigureAwait(false)
            : TrustSubjectRef.From(new PlatformActorId(studentActorId));

        try
        {
            await recordStudentPresent.HandleAsync(
                new RecordStudentPresentCommand(
                    Tenant(tenantId),
                    new ActOccurrenceId(occurrenceId),
                    subject,
                    TrustSubjectRef.From(new PlatformActorId(recordedByActorId)),
                    CommitKind.Booked, ActingAsHost: conduct.AsHost),
                cancellationToken).ConfigureAwait(false);
            return RosterActionResult.Success();
        }
        catch (InvalidOperationException ex) when (ex.Message is "act.occurrence_not_found" or "act.subject_already_holds_role")
        {
            return RosterActionResult.Failed(ex.Message);
        }
        // #2708 — every rejection this method never named. Act throws 17 codes, and each invariant added
        // later is an 18th: without a terminal arm they escape and take the circuit down.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return RosterActionResult.Failed(ex.Message);
        }
    }

    public async Task<MarkAllPresentResult> MarkAllStudentsPresentAsync(
        Guid? tenantId, Guid occurrenceId, Guid recordedByActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var conduct = await ConductOfOccurrenceAsync(scope.ServiceProvider, Tenant(tenantId), occurrenceId, new PlatformActorId(recordedByActorId), cancellationToken).ConfigureAwait(false);
        if (!conduct.May)
            return MarkAllPresentResult.Failed("act.not_conductor");

        try
        {
            var marked = await scope.ServiceProvider.GetRequiredService<MarkAllPresentHandler>().HandleAsync(
                new MarkAllPresentCommand(
                    Tenant(tenantId),
                    new ActOccurrenceId(occurrenceId),
                    TrustSubjectRef.From(new PlatformActorId(recordedByActorId)), ActingAsHost: conduct.AsHost),
                cancellationToken).ConfigureAwait(false);
            return MarkAllPresentResult.Success(marked);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return MarkAllPresentResult.Failed(ex.Message);
        }
    }

    public async Task<RosterActionResult> RecordTeacherPresentAsync(
        Guid? tenantId, Guid occurrenceId, Guid teacherActorId, Guid recordedByActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var conduct = await ConductOfOccurrenceAsync(scope.ServiceProvider, Tenant(tenantId), occurrenceId, new PlatformActorId(recordedByActorId), cancellationToken).ConfigureAwait(false);
        if (!conduct.May)
            return RosterActionResult.Failed("act.not_conductor");
        var recordTeacherPresent = scope.ServiceProvider.GetRequiredService<RecordTeacherPresentHandler>();

        try
        {
            await recordTeacherPresent.HandleAsync(
                new RecordTeacherPresentCommand(
                    Tenant(tenantId),
                    new ActOccurrenceId(occurrenceId),
                    TrustSubjectRef.From(new PlatformActorId(teacherActorId)),
                    TrustSubjectRef.From(new PlatformActorId(recordedByActorId)), ActingAsHost: conduct.AsHost),
                cancellationToken).ConfigureAwait(false);
            return RosterActionResult.Success();
        }
        catch (InvalidOperationException ex) when (ex.Message is "act.occurrence_not_found" or "act.subject_already_holds_role" or "act.role_already_taken")
        {
            return RosterActionResult.Failed(ex.Message);
        }
        // #2708 — every rejection this method never named. Act throws 17 codes, and each invariant added
        // later is an 18th: without a terminal arm they escape and take the circuit down.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return RosterActionResult.Failed(ex.Message);
        }
    }

    public async Task<RosterActionResult> ConfirmOwnPresenceAsync(Guid? tenantId, Guid occurrenceId, Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ConfirmOwnPresenceHandler>();
        try
        {
            await handler.HandleAsync(
                new ConfirmOwnPresenceCommand(Tenant(tenantId), new ActOccurrenceId(occurrenceId), TrustSubjectRef.From(new PlatformActorId(actorId))),
                cancellationToken).ConfigureAwait(false);
            return RosterActionResult.Success();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return RosterActionResult.Failed(ex.Message);
        }
    }

    public async Task<RosterActionResult> DeclineOwnPresenceAsync(Guid? tenantId, Guid occurrenceId, Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DeclineOwnPresenceHandler>();
        try
        {
            await handler.HandleAsync(
                new DeclineOwnPresenceCommand(Tenant(tenantId), new ActOccurrenceId(occurrenceId), TrustSubjectRef.From(new PlatformActorId(actorId))),
                cancellationToken).ConfigureAwait(false);
            return RosterActionResult.Success();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return RosterActionResult.Failed(ex.Message);
        }
    }

    public async Task<RosterActionResult> RecordPartNotFulfilledAsync(
        Guid? tenantId, Guid occurrenceId, ActRole role, Guid? subjectActorId, DateTimeOffset scheduledStartUtc, Guid recordedByActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var conduct = await ConductOfOccurrenceAsync(scope.ServiceProvider, Tenant(tenantId), occurrenceId, new PlatformActorId(recordedByActorId), cancellationToken).ConfigureAwait(false);
        if (!conduct.May)
            return RosterActionResult.Failed("act.not_conductor");
        var recordNotFulfilled = scope.ServiceProvider.GetRequiredService<RecordPartNotFulfilledHandler>();
        // #13667 — a child's row is named by their client card, so it resolves as the presence mark does.
        TrustSubjectRef? subject = subjectActorId is { } id && tenantId is { } space
            ? await ResolveWalkInSubjectAsync(scope.ServiceProvider, new TenantId(space), occurrenceId, id, cancellationToken).ConfigureAwait(false)
            : subjectActorId is { } actorId ? TrustSubjectRef.From(new PlatformActorId(actorId)) : null;

        try
        {
            await recordNotFulfilled.HandleAsync(
                new RecordPartNotFulfilledCommand(
                    Tenant(tenantId),
                    new ActOccurrenceId(occurrenceId),
                    TrustSubjectRef.From(new PlatformActorId(recordedByActorId)),
                    role,
                    scheduledStartUtc,
                    subject, ActingAsHost: conduct.AsHost),
                cancellationToken).ConfigureAwait(false);
            return RosterActionResult.Success();
        }
        catch (InvalidOperationException ex) when (ex.Message is "act.occurrence_not_found" or "attendance.window_not_expired")
        {
            return RosterActionResult.Failed(ex.Message);
        }
        // #2708 — every rejection this method never named. Act throws 17 codes, and each invariant added
        // later is an 18th: without a terminal arm they escape and take the circuit down.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return RosterActionResult.Failed(ex.Message);
        }
    }

    public async Task<RosterActionResult> AddWalkInAsync(
        Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid recordedByActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var conduct = await ConductOfOccurrenceAsync(scope.ServiceProvider, new TenantId(tenantId), occurrenceId, new PlatformActorId(recordedByActorId), cancellationToken).ConfigureAwait(false);
        if (!conduct.May)
            return RosterActionResult.Failed("act.not_conductor");
        var recordStudentPresent = scope.ServiceProvider.GetRequiredService<RecordStudentPresentHandler>();

        try
        {
            await recordStudentPresent.HandleAsync(
                new RecordStudentPresentCommand(
                    new TenantId(tenantId),
                    new ActOccurrenceId(occurrenceId),
                    TrustSubjectRef.From(new PlatformActorId(studentActorId)),
                    TrustSubjectRef.From(new PlatformActorId(recordedByActorId)),
                    CommitKind.WalkIn, ActingAsHost: conduct.AsHost),
                cancellationToken).ConfigureAwait(false);
            return RosterActionResult.Success();
        }
        // #2708 — one terminal arm for every code the aggregate declares, present and future. Named here
        // for the reader: act.subject_already_holds_role (the person is this class's host or teacher) and
        // act.occurrence_already_sealed / act.occurrence_abandoned (EnsureOpen) are the reachable ones.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return RosterActionResult.Failed(ex.Message);
        }
    }

    public async Task<AnonymousVisitorResult> AddAnonymousVisitorWalkInAsync(
        Guid tenantId, Guid occurrenceId, string? displayLabel, Guid recordedByActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        // Checked BEFORE creating the CRM record (#6362/#6373 review, Tesseract): a refusal here must
        // not leave an orphan anonymous Client behind with nothing attached to it.
        var conduct = await ConductOfOccurrenceAsync(scope.ServiceProvider, new TenantId(tenantId), occurrenceId, new PlatformActorId(recordedByActorId), cancellationToken).ConfigureAwait(false);
        if (!conduct.May)
            return AnonymousVisitorResult.Failed("act.not_conductor");

        var visitor = await _crmClient
            .CreateAnonymousVisitorAsync(new TenantId(tenantId), displayLabel, cancellationToken)
            .ConfigureAwait(false);

        var recordStudentPresent = scope.ServiceProvider.GetRequiredService<RecordStudentPresentHandler>();
        var subject = TrustSubjectRef.From(new TenantId(tenantId), new ClientId(visitor.Id));

        try
        {
            await recordStudentPresent.HandleAsync(
                new RecordStudentPresentCommand(
                    new TenantId(tenantId),
                    new ActOccurrenceId(occurrenceId),
                    subject,
                    TrustSubjectRef.From(new PlatformActorId(recordedByActorId)),
                    CommitKind.WalkIn, ActingAsHost: conduct.AsHost),
                cancellationToken).ConfigureAwait(false);

            // Re-read after the attach, same rule ConductorPhoneAddClient.AttachAsWalkInAsync follows: the part
            // it laid is what phase 3 (#6365) keys the payment order by.
            var attached = await scope.ServiceProvider.GetRequiredService<GetActOccurrenceQueryHandler>()
                .HandleAsync(new GetActOccurrenceQuery(new TenantId(tenantId), new ActOccurrenceId(occurrenceId)), cancellationToken).ConfigureAwait(false);
            var walkInPart = attached?.Parts.FirstOrDefault(p => p.Role == ActRole.Student && p.Subject == subject.Opaque && p.CommitKind == CommitKind.WalkIn);

            return AnonymousVisitorResult.Success(visitor.Id, visitor.FirstName, walkInPart?.PartId);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return AnonymousVisitorResult.Failed(ex.Message);
        }
    }

    // #6365 — a walk-in row is identified by its Subject's Opaque value regardless of kind, but
    // reconstructing TrustSubjectRef.From(PlatformActorId(opaque)) unconditionally silently builds the
    // WRONG subject for DEC-057's surrogate (Kind: TenantSurrogate) — the aggregate then matches no part
    // at all (found live: every walk-in action on an anonymous visitor's row refused with no code the
    // caller could act on). Re-reading the occurrence recovers the real Kind the same way
    // ConductorPhoneAddClient.AttachAsWalkInAsync re-reads after an attach.
    private async Task<TrustSubjectRef> ResolveWalkInSubjectAsync(
        IServiceProvider sp, TenantId tenant, Guid occurrenceId, Guid opaqueId, CancellationToken cancellationToken)
    {
        var occurrence = await sp.GetRequiredService<GetActOccurrenceQueryHandler>()
            .HandleAsync(new GetActOccurrenceQuery(tenant, new ActOccurrenceId(occurrenceId)), cancellationToken).ConfigureAwait(false);
        var part = occurrence?.Parts.FirstOrDefault(p => p.Subject == opaqueId);
        if (part is not null)
            return new TrustSubjectRef(part.IsPlatformRooted ? TrustSubjectKind.PlatformActor : TrustSubjectKind.TenantSurrogate, opaqueId);

        // #13667 — booked after the class was opened, so no part yet: an id that is a client card with no account is that card's surrogate.
        return await _crmClient.GetClientAsync(tenant, opaqueId, cancellationToken).ConfigureAwait(false) is { LinkedActorId: null }
            ? TrustSubjectRef.From(tenant, new ClientId(opaqueId))
            : TrustSubjectRef.From(new PlatformActorId(opaqueId));
    }

    public async Task<RosterActionResult> RemoveWalkInAsync(
        Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid removedByActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var conduct = await ConductOfOccurrenceAsync(scope.ServiceProvider, new TenantId(tenantId), occurrenceId, new PlatformActorId(removedByActorId), cancellationToken).ConfigureAwait(false);
        if (!conduct.May)
            return RosterActionResult.Failed("act.not_conductor");
        var removeWalkIn = scope.ServiceProvider.GetRequiredService<RemoveWalkInPartHandler>();
        var subject = await ResolveWalkInSubjectAsync(scope.ServiceProvider, new TenantId(tenantId), occurrenceId, studentActorId, cancellationToken).ConfigureAwait(false);

        try
        {
            await removeWalkIn.HandleAsync(
                new RemoveWalkInPartCommand(
                    new TenantId(tenantId),
                    new ActOccurrenceId(occurrenceId),
                    subject,
                    TrustSubjectRef.From(new PlatformActorId(removedByActorId)), ActingAsHost: conduct.AsHost),
                cancellationToken).ConfigureAwait(false);
            return RosterActionResult.Success();
        }
        // act.only_walk_in_removable and act.no_expected_part_for_subject are the aggregate's two refusals
        // here; the surface offers «Прибрати» only on a walk-in row, so both fire on a stale-list race
        // rather than on a key that should not have been there.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return RosterActionResult.Failed(ex.Message);
        }
    }

    public async Task<RosterActionResult> RetractPresenceAsync(
        Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid ruledByActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var conduct = await ConductOfOccurrenceAsync(scope.ServiceProvider, new TenantId(tenantId), occurrenceId, new PlatformActorId(ruledByActorId), cancellationToken).ConfigureAwait(false);
        if (!conduct.May)
            return RosterActionResult.Failed("act.not_conductor");
        var subject = await ResolveWalkInSubjectAsync(scope.ServiceProvider, new TenantId(tenantId), occurrenceId, studentActorId, cancellationToken).ConfigureAwait(false);

        try
        {
            await scope.ServiceProvider.GetRequiredService<HostResolvePresenceHandler>().HandleAsync(
                new HostResolvePresenceCommand(
                    new TenantId(tenantId),
                    new ActOccurrenceId(occurrenceId),
                    subject,
                    PartFulfilment.NotFulfilled,
                    TrustSubjectRef.From(new PlatformActorId(ruledByActorId)), ActingAsHost: conduct.AsHost),
                cancellationToken).ConfigureAwait(false);
            return RosterActionResult.Success();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return RosterActionResult.Failed(ex.Message);
        }
    }

    public async Task<RosterActionResult> RemoveWalkInAfterSealAsync(
        Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid byActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = new TenantId(tenantId);
        var (may, asOwner) = await ConductOfOccurrenceAsync(scope.ServiceProvider, tenant, occurrenceId, new PlatformActorId(byActorId), cancellationToken).ConfigureAwait(false);
        if (!may)
            return RosterActionResult.Failed("act.not_conductor");
        var subject = await ResolveWalkInSubjectAsync(scope.ServiceProvider, tenant, occurrenceId, studentActorId, cancellationToken).ConfigureAwait(false);

        try
        {
            await scope.ServiceProvider.GetRequiredService<RemoveWalkInAfterSealHandler>().HandleAsync(
                new RemoveWalkInAfterSealCommand(tenant, new ActOccurrenceId(occurrenceId), subject, TrustSubjectRef.From(new PlatformActorId(byActorId)), asOwner),
                cancellationToken).ConfigureAwait(false);
            return RosterActionResult.Success();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return RosterActionResult.Failed(ex.Message);
        }
    }

    public async Task<RosterActionResult> AddWalkInAfterSealAsync(
        Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid byActorId, CancellationToken cancellationToken, Guid? membershipId = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = new TenantId(tenantId);
        var (may, asOwner) = await ConductOfOccurrenceAsync(scope.ServiceProvider, tenant, occurrenceId, new PlatformActorId(byActorId), cancellationToken).ConfigureAwait(false);
        if (!may)
            return RosterActionResult.Failed("act.not_conductor");

        try
        {
            var result = await scope.ServiceProvider.GetRequiredService<AddWalkInAfterSealHandler>().HandleAsync(
                new AddWalkInAfterSealCommand(
                    tenant, new ActOccurrenceId(occurrenceId),
                    TrustSubjectRef.From(new PlatformActorId(studentActorId)), TrustSubjectRef.From(new PlatformActorId(byActorId)), asOwner, membershipId),
                cancellationToken).ConfigureAwait(false);
            await TrustEligibilityLedgerComposer.ComposeAsync(scope.ServiceProvider, tenant, result.RaisedEligibilities, cancellationToken).ConfigureAwait(false);
            return RosterActionResult.Success();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return RosterActionResult.Failed(ex.Message);
        }
    }

    public async Task<RosterActionResult> CorrectPresenceAfterSealAsync(
        Guid tenantId, Guid occurrenceId, Guid studentActorId, bool present, Guid byActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = new TenantId(tenantId);
        var (may, asOwner) = await ConductOfOccurrenceAsync(scope.ServiceProvider, tenant, occurrenceId, new PlatformActorId(byActorId), cancellationToken).ConfigureAwait(false);
        if (!may)
            return RosterActionResult.Failed("act.not_conductor");
        var subject = await ResolveWalkInSubjectAsync(scope.ServiceProvider, tenant, occurrenceId, studentActorId, cancellationToken).ConfigureAwait(false);

        try
        {
            var result = await scope.ServiceProvider.GetRequiredService<CorrectPresenceAfterSealHandler>().HandleAsync(
                new CorrectPresenceAfterSealCommand(
                    tenant, new ActOccurrenceId(occurrenceId), subject,
                    present ? PartFulfilment.Present : PartFulfilment.NotFulfilled,
                    TrustSubjectRef.From(new PlatformActorId(byActorId)), asOwner),
                cancellationToken).ConfigureAwait(false);
            await TrustEligibilityLedgerComposer.ComposeAsync(scope.ServiceProvider, tenant, result.RaisedEligibilities, cancellationToken).ConfigureAwait(false);
            return RosterActionResult.Success();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return RosterActionResult.Failed(ex.Message);
        }
    }

    public async Task<IReadOnlyList<WalkInCandidateDto>> SearchWalkInCandidatesAsync(
        Guid tenantId, string searchTerm, IReadOnlyCollection<Guid> excludeActorIds, CancellationToken cancellationToken)
    {
        // PAGE UNTIL FILLED, don't filter one page and hope. The CRM search cannot express these three
        // exclusions (it filters on the term alone and orders by LastName), so they are applied here —
        // and a single page of 40 is silently a wrong answer, not merely a short one: in a studio whose
        // matching clients run past that page, every returned row can be excluded and the picker then
        // says «nobody found by that name» while addable people sit further down the alphabet. A larger
        // page only moves that threshold. Found in review; the first cut's comment claimed the opposite.
        var tenant = new TenantId(tenantId);
        var found = new List<WalkInCandidateDto>();

        for (var page = 1; page <= MaxCandidatePages && found.Count < CandidateLimit; page++)
        {
            var result = await _crmClient.SearchClientsAsync(
                tenant, searchTerm, page, CandidatePageSize, cancellationToken).ConfigureAwait(false);

            foreach (var c in result.Items)
            {
                if (c.IsErased || c.LinkedActorId is not { } actorId || excludeActorIds.Contains(actorId))
                    continue;
                found.Add(new WalkInCandidateDto(actorId, $"{c.FirstName} {c.LastName}"));
                if (found.Count == CandidateLimit) break;
            }

            if (!result.HasNextPage) break;
        }

        return found;
    }

    // Confirmed bookings whose client already has a platform identity (register-and-claim) — the only
    // students a Pending part / TrustSubjectRef can currently represent. #2278.
    // #12719 — a class with no studio: the people who booked are platform actors with no CRM record anywhere, so the roster names them from their own profile
    // (the teacher sees who booked their class, as «Записані» does) and has no unlinked half.
    private async Task<(IReadOnlyList<(Guid ClientId, Guid ActorId, string DisplayName, Guid BookingId, DateTimeOffset? OnlineJoinedAtUtc, bool IsChild)> Linked,
                       IReadOnlyList<UnlinkedParticipantDto> Unlinked)> ResolveStudioLessStudentsAsync(Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var entries = await scope.ServiceProvider.GetRequiredService<GetVenuelessClassRosterHandler>()
            .HandleAsync(new GetVenuelessClassRosterQuery(new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(slotId)), cancellationToken).ConfigureAwait(false);
        var linked = new List<(Guid, Guid, string, Guid, DateTimeOffset?, bool)>();
        foreach (var entry in entries.Where(e => e.Status == nameof(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Confirmed)))
            linked.Add((Guid.Empty, entry.ParticipantActorId,
                await ProfileNameAsync(scope.ServiceProvider, entry.ParticipantActorId, cancellationToken).ConfigureAwait(false), entry.BookingId.Value, null, false));
        return (linked, []);
    }

    private static async Task<string> ProfileNameAsync(IServiceProvider sp, Guid actorId, CancellationToken cancellationToken)
        => (await sp.GetRequiredService<IStudentClient>().GetOwnProfileAsync(new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false))?.DisplayName ?? string.Empty;

    // One pass over the slot's confirmed bookings, splitting them by whether the person behind the booking
    // can be a trust subject at all. Both halves come from the same reads — #3126 names the unlinked half
    // instead of counting it, and needed no new query to do so.
    private async Task<(IReadOnlyList<(Guid ClientId, Guid ActorId, string DisplayName, Guid BookingId, DateTimeOffset? OnlineJoinedAtUtc, bool IsChild)> Linked,
                       IReadOnlyList<UnlinkedParticipantDto> Unlinked)> ResolveConfirmedStudentsAsync(
        TenantId? tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        if (tenantId is not { } studio)
            return await ResolveStudioLessStudentsAsync(slotId, cancellationToken).ConfigureAwait(false);

        var bookings = await _bookingClient.GetSlotBookingsAsync(studio, slotId, cancellationToken).ConfigureAwait(false);
        var linked = new List<(Guid, Guid, string, Guid, DateTimeOffset?, bool)>();
        var unlinked = new List<UnlinkedParticipantDto>();

        foreach (var booking in bookings.Where(b => b.Status == "Confirmed"))
        {
            // #7480 — a practitioner's class in a rented hall is booked by the student's own actor under this tenant: the
            // actor IS the trust subject, there is no studio Client to resolve (booking.ClientId throws), and the studio
            // gets no name for a person it holds no CRM record of — the leader reads the people on their own surfaces.
            if (booking.SubjectKind == BookingSubjectKind.PlatformActor)
            {
                linked.Add((Guid.Empty, booking.SubjectId, string.Empty, booking.Id, booking.OnlineJoinedAtUtc, false));
                continue;
            }

            var client = await _crmClient.GetClientAsync(studio, booking.ClientId, cancellationToken).ConfigureAwait(false);
            if (client is null)
            {
                // The booking's CRM record does not resolve — a hard-deleted or cross-tenant row. There is
                // no name to render, but skipping it silently drops a body that was in the room from the
                // roster ENTIRELY, where the count this replaced at least included it (review 2026-07-20).
                // Named-as-unknown on the roster AND logged with the booking id so an operator can repair.
                unlinked.Add(new UnlinkedParticipantDto(string.Empty, booking.MembershipId is not null, ClientRecordMissing: true, ClientId: booking.ClientId, BookingId: booking.Id));
                _logger.LogWarning(
                    "Roster for slot {SlotId}: confirmed booking {BookingId} references CRM client {ClientId}, "
                    + "which did not resolve (hard-deleted or cross-tenant). Shown on the roster as an unnamed "
                    + "participant; no visit can be drawn.",
                    slotId, booking.Id, booking.ClientId);
                continue;
            }

            // Erase() NULLS LinkedActorId (Client.cs:227), so an erased client is unlinked BY CONSTRUCTION —
            // naming them here would put «[erased] [erased]» on the roster, and erasure would ADD a row where
            // a markable one used to be. The same exclusion SealedVisitConsumptionAdapter makes: an erased
            // client is not a person to charge, and not a person to name either.
            if (client.IsErased)
                continue;

            if (client.LinkedActorId is { } actorId)
                linked.Add((client.Id, actorId, $"{client.FirstName} {client.LastName}", booking.Id, booking.OnlineJoinedAtUtc, false));
            // #13667 — a child on the family's membership has no account: the row's id is the client card, their surrogate subject.
            else if (await IsChildMemberAsync(studio, booking.MembershipId, client.Id, cancellationToken).ConfigureAwait(false))
                linked.Add((client.Id, client.Id, $"{client.FirstName} {client.LastName}".Trim(), booking.Id, booking.OnlineJoinedAtUtc, true));
            else
                unlinked.Add(new UnlinkedParticipantDto(
                    $"{client.FirstName} {client.LastName}",
                    booking.MembershipId is not null,
                    ClientId: client.Id,
                    BookingId: booking.Id));
        }

        return (linked, unlinked);
    }

    private static TrustSubjectRef SubjectOf(TenantId tenant, Guid actorId, Guid clientId, bool isChild)
        => isChild ? TrustSubjectRef.From(tenant, new ClientId(clientId)) : TrustSubjectRef.From(new PlatformActorId(actorId));

    private async Task<bool> IsChildMemberAsync(TenantId tenant, Guid? membershipId, Guid clientId, CancellationToken cancellationToken)
    {
        if (membershipId is null)
            return false;

        await using var scope = _scopeFactory.CreateAsyncScope();
        return await SharedMembershipChild.IsAsync(scope.ServiceProvider.GetRequiredService<IMembershipRepository>(), tenant, membershipId, clientId, cancellationToken).ConfigureAwait(false);
    }
}

public sealed record OpenOccurrenceResult(OpenOccurrenceResultKind Kind, Guid? OccurrenceId = null, string? ErrorCode = null)
{
    public static OpenOccurrenceResult Opened(Guid occurrenceId) => new(OpenOccurrenceResultKind.Opened, occurrenceId);
    public static OpenOccurrenceResult AlreadyOpen() => new(OpenOccurrenceResultKind.AlreadyOpen);
    public static OpenOccurrenceResult SlotNotFound() => new(OpenOccurrenceResultKind.SlotNotFound);

    // #2708 — the domain said no for a reason this result has no word for. Act throws 17 codes; this
    // client names 4. Without this the other 13 escaped and killed the circuit.
    public static OpenOccurrenceResult Refused(string code) => new(OpenOccurrenceResultKind.Refused, ErrorCode: code);
}

public enum OpenOccurrenceResultKind
{
    Opened,
    AlreadyOpen,
    SlotNotFound,
    Refused
}

public sealed record SealOccurrenceResult(SealOccurrenceResultKind Kind, string? ErrorCode = null)
{
    public static SealOccurrenceResult Sealed() => new(SealOccurrenceResultKind.Sealed);
    public static SealOccurrenceResult AlreadySealed() => new(SealOccurrenceResultKind.AlreadySealed);
    public static SealOccurrenceResult NotOpen() => new(SealOccurrenceResultKind.NotOpen);
    public static SealOccurrenceResult HasPendingParts() => new(SealOccurrenceResultKind.HasPendingParts);

    public static SealOccurrenceResult Refused(string code) => new(SealOccurrenceResultKind.Refused, ErrorCode: code);
}

public enum SealOccurrenceResultKind
{
    Sealed,
    AlreadySealed,
    NotOpen,
    HasPendingParts,
    Refused
}

// #2278 — the ClassConductSheet roster. UnlinkedStudents surfaces confirmed bookings whose client has
// no platform identity: not markable (DEC-057's surrogate TrustSubjectRef isn't implemented yet), but
// NAMED — #3126 replaced the bare count this used to be. A host cannot act on «+1 незареєстрованих»:
// it names nobody to ask, and the studio's own loss is not in it at all.
// UnlinkedTeacherName (#2719): the class HAS a named teacher, but that person has not linked a platform
// identity (DEC-032), so they cannot be a trust subject and cannot be marked. Before this they were shown
// as a normal, markable row keyed by the studio-instructor row id — a fabricated subject. Naming them in a
// note is the honest form: dropping the row silently would tell the host their class has no teacher.
public sealed record RosterDto(
    RosterStateKind State,
    Guid? OccurrenceId,
    IReadOnlyList<RosterRowDto> Rows,
    IReadOnlyList<UnlinkedParticipantDto> UnlinkedStudents,
    string? UnlinkedTeacherName = null,
    bool PractitionerClassInHall = false,
    // DEC-390 — a sealed class's last moment for fixing the list; null while the class is not sealed.
    DateTimeOffset? CorrectionWindowEndsAt = null);

public enum RosterStateKind { NotOpen, Open, Sealed }

// CommitKind (#3932) is what makes a row REMOVABLE, and it has to travel: the surface cannot re-derive
// «did this person walk in» from a name and a fulfilment. It defaults to Booked so the host/teacher rows —
// which hold no commit kind of their own — read as the ordinary case rather than as walk-ins.
// SelfAttested (#3932) is the second half of "is this row removable". A walk-in who has since vouched
// for their own presence is NOT — corroboration is what wakes the dormant trust edge (#3254/#3089), so
// deleting it destroys the person's own word. The aggregate refuses it; this is how the surface knows
// not to offer the key in the first place.
public sealed record RosterRowDto(
    ActRole Role,
    Guid? ActorId,
    string DisplayName,
    PartFulfilment Fulfilment,
    CommitKind CommitKind = CommitKind.Booked,
    bool SelfAttested = false,
    Guid PartId = default,
    bool OwnPaymentRequested = false,
    bool OwnPaymentSettled = false,
    Guid? BookingId = null,
    string? AvatarRef = null,
    // DEC-390 — the act.* key saying why a sealed class's row cannot be corrected; null when it can (or the class is not sealed).
    string? CorrectionLock = null,
    // DEC-459 — a visit was drawn for this mark (a closed class only): taking the mark off gives it back.
    bool VisitDrawn = false,
    // D52-X59 — set only when another drawn row repeats this one's name: the phone tail, or null for «номер приховано».
    NamesakeMark? Namesake = null)
{
    // DEC-148 rule 2 — once the conductor asked a walk-in to pay, money may land on its order at any moment, so
    // the part is not removable (act.walk_in_with_own_payment_not_removable); the surface must not offer a key
    // the aggregate refuses.
    // #7328 — a walk-in who holds a booking is not removed: deleting the part would leave a confirmed booking behind. «Не з'явився» retracts it.
    public bool IsRemovableWalkIn => CommitKind == CommitKind.WalkIn && !SelfAttested && !OwnPaymentRequested && !OwnPaymentSettled && BookingId is null;
}

// A person the host may add as a walk-in. Carries the ACTOR id, not the client id: the roster records a
// TrustSubjectRef, and a CRM client row is not a person (ADR-0016) — the same substitution that recorded a
// teacher's trust signal against an instructor row id in #2719.
public sealed record WalkInCandidateDto(Guid ActorId, string DisplayName);

/// <summary>
/// A confirmed booking whose client has no platform account (#3126). Named, never counted.
/// </summary>
/// <param name="HoldsUnchargedMembership">
/// The booking recorded a membership the seal could not draw on — a visit the studio is owed and will
/// not otherwise learn about. FALSE means they owe nothing: they paid another way (pay-per-class, #3096).
/// The two must not read the same on the roster; collapsing them hides the only half that costs money.
/// Same field <c>SealedVisitConsumptionAdapter</c> builds its `unchargeable` warning from.
/// </param>
/// <param name="ClientRecordMissing">
/// The booking's CRM client did not resolve at all, so there is no name — a hard-deleted or cross-tenant
/// row. <c>DisplayName</c> is empty and the surface substitutes a label; the projection does not fabricate
/// user-facing copy. Such a booking is NOT dropped: the first cut of #3126 skipped it silently, where the
/// bare count it replaced had at least included it — a surface built to stop people vanishing into a
/// number must not vanish one entirely (review, 2026-07-20).
/// </param>
public sealed record UnlinkedParticipantDto(
    string DisplayName,
    bool HoldsUnchargedMembership,
    bool ClientRecordMissing = false,
    Guid? ClientId = null,
    Guid? BookingId = null);

public sealed record RosterActionResult(bool IsSuccess, string? ErrorCode = null)
{
    public static RosterActionResult Success() => new(true);
    public static RosterActionResult Failed(string errorCode) => new(false, errorCode);
}

public sealed record MarkAllPresentResult(bool IsSuccess, int Marked = 0, string? ErrorCode = null)
{
    public static MarkAllPresentResult Success(int marked) => new(true, marked);
    public static MarkAllPresentResult Failed(string errorCode) => new(false, 0, errorCode);
}

// #6365 — carries the newly-created anonymous visitor's ClientId, assigned display label and (after the
// start) walk-in PartId back to the caller — the part id is what phase 3's payment step keys the order
// by (ClassPaymentSubject.WalkIn), the same way ConductorPhoneAddClient.PhoneAddConfirmResult does for a
// phone-confirmed walk-in.
public sealed record AnonymousVisitorResult(bool IsSuccess, Guid? ClientId = null, string? DisplayName = null, Guid? WalkInPartId = null, string? ErrorCode = null)
{
    public static AnonymousVisitorResult Success(Guid clientId, string displayName, Guid? walkInPartId = null) => new(true, clientId, displayName, walkInPartId);
    public static AnonymousVisitorResult Failed(string errorCode) => new(false, ErrorCode: errorCode);
}
