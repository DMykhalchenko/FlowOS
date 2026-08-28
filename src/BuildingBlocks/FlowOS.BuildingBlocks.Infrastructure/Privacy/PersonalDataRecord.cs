// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Infrastructure.Privacy;

// One record of personal data, described by the event that carried it and filed under the person it
// concerns (#4618). A data-subject export is assembled by reading these for one actor, which is why
// assembly is a single indexed read instead of a fan-out across modules.
//
// Written by DomainEventOutboxInterceptor in the SAME transaction as the aggregate that raised the
// event — exactly like the OutboxMessage beside it, and for the same reason: a record of personal
// data exists if and only if the change that produced it committed. That also means the projection
// can never lag behind the data, so there is no staleness window for an export to be silently wrong
// about.
//
// Deliberately NOT a domain type, on the reasoning OutboxMessage states next door: it is a
// persistence record ABOUT domain events, not a concept in any bounded context. It is also the
// project's first PERSISTED projection — every other read model is computed on read
// (docs/domain/read-models.md). The reason this one cannot be is the whole point of #4618: computing
// it would mean asking every module about one actor across every tenant, which is the cross-tenant
// question this design exists never to ask.
public sealed class PersonalDataRecord
{
    public long Id { get; private set; }

    // The export key: whose file this belongs in.
    //
    // NULLABLE, and the null state is the interesting one. An event names a tenant-local client; the
    // account that client belongs to is CRM's knowledge and resolving it needs a query, which must not
    // happen inside SaveChanges. So the row is written unresolved and a background pass fills this in.
    //
    // A row whose actor never resolves is not a failure: a client who has no account belongs in
    // nobody's export, and that is the correct outcome rather than a stuck job. The count of
    // unresolved rows is worth a metric — it is where a broken linking path would show up.
    public PlatformActorId? ActorId { get; private set; }

    // Who the data was about as the EVENT saw it, kept alongside the resolved actor rather than
    // replaced by it. A client row and the account later linked to it are different facts, and an
    // export that collapsed them could not answer "which studio held this".
    public PersonalDataSubjectKind SubjectKind { get; private set; }
    public Guid SubjectId { get; private set; }
    public TenantId? SubjectTenantId { get; private set; }

    // Dot-namespaced, the same idiom as the domain error keys: crm.client, booking.booking.
    public string Section { get; private set; } = string.Empty;

    // The described fields as a JSON object. Deliberately opaque here — the shape is the describing
    // event's business, and a column per field would make every new field a migration.
    public string Fields { get; private set; } = string.Empty;

    public PersonalDataRecordOrigin Origin { get; private set; }

    // When the resolution pass last tried to attach this row to an account, and null until it has.
    //
    // It exists to stop the pass STARVING, which a batch ordered by id alone quietly does: a client who
    // never signs up is unresolvable forever, so the oldest such rows would fill every batch and no row
    // written afterwards would ever be looked at again. Nothing would fail; the projection would simply
    // stop catching up. Ordering by this column, nulls first, puts a row that has been tried behind the
    // rows that have not.
    public DateTimeOffset? ActorResolutionAttemptedAtUtc { get; private set; }

    // When the DOMAIN says it happened, carried from the event rather than stamped on write: a record
    // written by a backfill must not date itself to the day the job ran.
    public DateTimeOffset OccurredAtUtc { get; private set; }

    private PersonalDataRecord() { }

    public static PersonalDataRecord Described(
        PersonalDataSubject subject,
        string section,
        string fields,
        DateTimeOffset occurredAtUtc) =>
        Create(subject, section, fields, occurredAtUtc, PersonalDataRecordOrigin.Event);

    // The one-time backfill's half of Described (#4629): same shape, Origin=Backfill instead of Event.
    // occurredAtUtc is the DOMAIN moment the aggregate reports for the state being described (e.g. a
    // booking's RequestedAtUtc/ConfirmedAtUtc/CancelledAtUtc), never the day the job ran — see
    // PersonalDataRecordOrigin.Backfill.
    public static PersonalDataRecord Backfilled(
        PersonalDataSubject subject,
        string section,
        string fields,
        DateTimeOffset occurredAtUtc) =>
        Create(subject, section, fields, occurredAtUtc, PersonalDataRecordOrigin.Backfill);

    private static PersonalDataRecord Create(
        PersonalDataSubject subject,
        string section,
        string fields,
        DateTimeOffset occurredAtUtc,
        PersonalDataRecordOrigin origin) =>
        new()
        {
            ActorId = subject.Kind == PersonalDataSubjectKind.Actor ? new PlatformActorId(subject.Id) : null,
            SubjectKind = subject.Kind,
            SubjectId = subject.Id,
            SubjectTenantId = subject.TenantId,
            Section = section,
            Fields = fields,
            Origin = origin,
            OccurredAtUtc = occurredAtUtc,
        };

    // Filled by the resolution pass for Client subjects. Idempotent: resolving twice to the same actor
    // is the ordinary case under a retry, and re-resolving to a DIFFERENT one would mean a client was
    // relinked, which CRM refuses outright (crm.client_already_linked_to_different_actor).
    public void ResolveActor(PlatformActorId actorId) => ActorId ??= actorId;

    // Recorded whether or not the attempt found an account: an unresolvable row must move to the back
    // of the queue exactly like a resolved one, or it keeps its place at the front forever.
    public void RecordResolutionAttempt(DateTimeOffset now) => ActorResolutionAttemptedAtUtc = now;
}
