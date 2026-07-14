using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Scheduling;
using PractitionerActRole = FlowOS.Modules.Practitioner.Domain.TrustLedger.ActRole;
using PractitionerTrustSubjectRef = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustSubjectRef;
using TrustActType = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustActType;
using TrustEdgeKind = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustEdgeKind;
using WeightConfigVersion = FlowOS.Modules.Practitioner.Domain.TrustLedger.WeightConfigVersion;

namespace FlowOS.Web.Student;

// One edge the student may still appraise on a finished act, already named for display. Subject is the
// opaque PlatformActorId of the teacher/host; Sentiment is chosen on the page (null = no signal).
public sealed record ReflectionEdgeView(Guid Subject, ActRole EdgeKind, string DisplayName, string About);

// The trust-reflection surface (T3c): the event recap stitched from the scheduling event-detail and the
// self-only pending edges from the Attendance reflection inbox.
public sealed record TrustReflectionViewModel(
    Guid OccurrenceId,
    string Discipline,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string StudioName,
    string TeacherName,
    int Attendees,
    IReadOnlyList<ReflectionEdgeView> Edges);

public interface ITrustReflectionClient
{
    // Self-only: returns the recap + pending edges for this occurrence, or null when nothing is pending
    // (already appraised, window closed, or the caller was not present).
    Task<TrustReflectionViewModel?> GetAsync(Guid selfActor, Guid occurrenceId, CancellationToken cancellationToken);

    Task IssueAsync(Guid occurrenceId, Guid selfActor, Guid subject, ActRole edgeKind, TrustSentiment sentiment, CancellationToken cancellationToken);
}

public sealed class TrustReflectionClient : ITrustReflectionClient
{
    // Trust-ledger weight config version — pinned the same way the demo seeders pin it (D3/DEC-027
    // forward-only weighting); real config selection is out of scope here (#1098).
    private const string WeightVersion = "neutral-v1";

    private readonly GetOccurrencesAwaitingReflectionQueryHandler _inbox;
    private readonly IssueTrustSignalHandler _issue;
    private readonly IEventDetailClient _events;
    private readonly IActOccurrenceRepository _occurrences;

    // Interim direct-call wiring (AGENTS.md #1904) — the trust ledger has no event dispatcher yet
    // (#2544), so this Web-layer composition is the sanctioned path from TrustSignalIssued's intent
    // to AppendActEntry until the outbox lands.
    private readonly GetTrustLedgerHandler _getLedger;
    private readonly OpenTrustLedgerHandler _openLedger;
    private readonly AppendActEntryHandler _appendActEntry;

    public TrustReflectionClient(
        GetOccurrencesAwaitingReflectionQueryHandler inbox,
        IssueTrustSignalHandler issue,
        IEventDetailClient events,
        IActOccurrenceRepository occurrences,
        GetTrustLedgerHandler getLedger,
        OpenTrustLedgerHandler openLedger,
        AppendActEntryHandler appendActEntry)
    {
        _inbox = inbox;
        _issue = issue;
        _events = events;
        _occurrences = occurrences;
        _getLedger = getLedger;
        _openLedger = openLedger;
        _appendActEntry = appendActEntry;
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
    private async Task<TenantId?> TenantOfAsync(Guid occurrenceId, CancellationToken cancellationToken)
        => await _occurrences
            .FindTenantOfAsync(new ActOccurrenceId(occurrenceId), cancellationToken)
            .ConfigureAwait(false);

    public async Task<TrustReflectionViewModel?> GetAsync(Guid selfActor, Guid occurrenceId, CancellationToken cancellationToken)
    {
        if (await TenantOfAsync(occurrenceId, cancellationToken).ConfigureAwait(false) is not { } tenant)
            return null;

        var pending = await _inbox.HandleAsync(
            new GetOccurrencesAwaitingReflectionQuery(tenant, TrustSubjectRef.From(new PlatformActorId(selfActor)), DateTimeOffset.UtcNow),
            cancellationToken).ConfigureAwait(false);

        var occurrence = pending.FirstOrDefault(o => o.OccurrenceId == occurrenceId);
        if (occurrence is null)
            return null;

        var recap = await _events.GetAsync(occurrence.SlotId, cancellationToken).ConfigureAwait(false);
        var teacherName = recap?.InstructorDisplayName ?? string.Empty;
        var studioName = recap?.StudioName ?? string.Empty;

        // Teacher edge → knowledge & practice; Host edge → conditions & safety. Teacher rows first (mockup).
        var edges = occurrence.PendingEdges
            .OrderBy(e => e.EdgeKind == ActRole.Teacher ? 0 : 1)
            .Select(e => e.EdgeKind == ActRole.Teacher
                ? new ReflectionEdgeView(e.Subject, e.EdgeKind, teacherName, "знання й практика")
                : new ReflectionEdgeView(e.Subject, e.EdgeKind, studioName, "умови й безпека"))
            .ToList();

        // THE ACT ANSWERS FOR ITSELF (#2598). This number used to be `recap.Booked` — the slot's BOOKING
        // count, out of Scheduling. A booking is an intention someone declared beforehand; a part is what
        // actually happened, and the act records exactly who was Present. Reading the wrong one told a
        // student who had just been in the room that «Присутні ✓ 0», on the single screen that exists to
        // ask them for an honest judgement about another person. The recap is still Scheduling's for the
        // things Scheduling owns — time, discipline, teacher, studio — and no longer for this.
        return new TrustReflectionViewModel(
            occurrence.OccurrenceId,
            recap?.Title ?? string.Empty,
            recap?.StartUtc ?? occurrence.SealedAt,
            recap?.EndUtc ?? occurrence.SealedAt,
            studioName,
            teacherName,
            occurrence.StudentsPresent,
            edges);
    }

    public async Task IssueAsync(Guid occurrenceId, Guid selfActor, Guid subject, ActRole edgeKind, TrustSentiment sentiment, CancellationToken cancellationToken)
    {
        if (await TenantOfAsync(occurrenceId, cancellationToken).ConfigureAwait(false) is not { } tenant)
            return;

        await _issue.HandleAsync(
            new IssueTrustSignalCommand(
                tenant,
                new ActOccurrenceId(occurrenceId),
                TrustSubjectRef.From(new PlatformActorId(selfActor)),
                TrustSubjectRef.From(new PlatformActorId(subject)),
                edgeKind,
                sentiment),
            cancellationToken).ConfigureAwait(false);

        await AppendToTrustLedgerAsync(selfActor, subject, edgeKind, sentiment, cancellationToken).ConfigureAwait(false);
    }

    // Interim direct-call wiring (AGENTS.md #1904): mirrors the attendance signal above into the
    // recipient's trust ledger — the event path (TrustSignalIssued → AppendActEntry) has no
    // dispatcher yet (#2544), so the Web layer composes the two modules directly.
    //
    // Strengthened signals move the ledger today. Weakened signals' magnitude/sign is a
    // community-governance decision not yet made (DEC-027; #2723 follow-up); the handler's own
    // governed-config guard refuses to append one, and that refusal is expected and withheld here —
    // the attendance signal itself was still recorded either way (#2723).
    private async Task AppendToTrustLedgerAsync(
        Guid selfActor, Guid subject, ActRole edgeKind, TrustSentiment sentiment, CancellationToken cancellationToken)
    {
        var actType = ResolveActType(edgeKind, sentiment);
        var subjectActorId = new PlatformActorId(subject);

        if (await _getLedger.HandleAsync(new GetTrustLedgerQuery(subjectActorId), cancellationToken).ConfigureAwait(false) is null)
            await _openLedger.HandleAsync(new OpenTrustLedgerCommand(subjectActorId), cancellationToken).ConfigureAwait(false);

        var signallerRef = PractitionerTrustSubjectRef.From(new PlatformActorId(selfActor));
        var subjectRef = PractitionerTrustSubjectRef.From(subjectActorId);
        var practitionerEdgeKind = edgeKind == ActRole.Teacher ? TrustEdgeKind.Knowledge : TrustEdgeKind.Space;
        var practitionerRole = edgeKind == ActRole.Teacher ? PractitionerActRole.Teacher : PractitionerActRole.Host;

        try
        {
            await _appendActEntry.HandleAsync(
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

    private static TrustActType ResolveActType(ActRole edgeKind, TrustSentiment sentiment) =>
        (edgeKind, sentiment) switch
        {
            (ActRole.Teacher, TrustSentiment.Strengthened) => TrustActType.KnowledgeStrengthened,
            (ActRole.Teacher, TrustSentiment.Weakened) => TrustActType.KnowledgeWeakened,
            (ActRole.Host, TrustSentiment.Strengthened) => TrustActType.SpaceStrengthened,
            (ActRole.Host, TrustSentiment.Weakened) => TrustActType.SpaceWeakened,
            _ => throw new InvalidOperationException("trust.reflection_edge_kind_not_supported"),
        };
}
