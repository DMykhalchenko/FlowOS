// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Compliance.Domain.ValueObjects;

namespace FlowOS.Modules.Compliance.Domain.Aggregates;

// The contact-disclosure audit control (#3128/#6142, docs/architecture/privacy-and-compliance.md →
// Deferred Controls). An append-only fact: "this viewer was shown this subject's contact data at this
// time" — nothing about a disclosure is ever revised, so there is no mutator, only Record(...).
//
// Deliberately does NOT key on the client whose contact was shown (rule #3) — only the VIEWER
// (ViewerActorId) + the subject they were looking at (Subject) + the tenant, so erasing the client
// leaves the fact of the disclosure intact. This is an audit of ACCESS, not of client data, and is why
// EmptinessProbeRegistryCoverageTests excludes it the same way it excludes OperatorAuditEntry: probing
// ViewerActorId would make every host who has ever opened a payment or a roster read as "has data"
// regardless of their own account's data.
public sealed class ContactDisclosure : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public ContactDisclosureId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public PlatformActorId ViewerActorId { get; private set; }
    public DisclosedSubjectKind SubjectKind { get; private set; }
    public Guid SubjectId { get; private set; }
    public DateTimeOffset DisclosedAt { get; private set; }

    public DisclosedSubjectRef Subject => new(SubjectKind, SubjectId);

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    private ContactDisclosure() { }

    private ContactDisclosure(
        ContactDisclosureId id, TenantId tenantId, PlatformActorId viewer, DisclosedSubjectRef subject, DateTimeOffset disclosedAt)
    {
        Id = id;
        TenantId = tenantId;
        ViewerActorId = viewer;
        SubjectKind = subject.Kind;
        SubjectId = subject.Id;
        DisclosedAt = disclosedAt;
    }

    // Rule #2 (Deferred Controls) — written by the read that returns the data, never at key-render time.
    // Rule #4 — callers must only call this where data was ACTUALLY returned; a refusal is not a
    // disclosure and writes nothing (enforced by the callers, not here — this type has no way to know
    // what its caller refused).
    public static ContactDisclosure Record(TenantId tenantId, PlatformActorId viewer, DisclosedSubjectRef subject)
        => new(ContactDisclosureId.New(), tenantId, viewer, subject, DateTimeOffset.UtcNow);
}
