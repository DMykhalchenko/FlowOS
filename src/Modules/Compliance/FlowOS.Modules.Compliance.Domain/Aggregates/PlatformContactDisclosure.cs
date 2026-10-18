// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Compliance.Domain.ValueObjects;

namespace FlowOS.Modules.Compliance.Domain.Aggregates;

// The platform-scoped sibling of ContactDisclosure (DEC-153, #6561, docs/architecture/
// privacy-and-compliance.md → Deferred Controls → Platform-scoped disclosures). A teacher reading a
// platform student's contact through a TeacherStudentEdge has no tenant on either side (DEC-011 (only its InstructorAssignment part is DEC-031's)), so
// ContactDisclosure (ITenantOwned) cannot record it. This records the same fact — "this viewer was
// shown this subject's contact data at this time" — under the same four rules, keyed on two platform
// actors instead of a tenant + viewer: append-only, no mutator, only Record(...).
//
// Deliberately does NOT key on the contact value (rule #3) — only the VIEWER (ActorId) + the STUDENT
// (StudentActorId) they were looking at, so the record survives either actor's own data changing.
// ContactDisclosure itself is unchanged (DEC-153 decision #3): blending a studio-client audit with a
// platform-person audit onto one type was rejected explicitly.
public sealed class PlatformContactDisclosure : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public PlatformContactDisclosureId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public PlatformActorId StudentActorId { get; private set; }
    public DateTimeOffset DisclosedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    private PlatformContactDisclosure() { }

    private PlatformContactDisclosure(
        PlatformContactDisclosureId id, PlatformActorId viewer, PlatformActorId student, DateTimeOffset disclosedAt)
    {
        Id = id;
        ActorId = viewer;
        StudentActorId = student;
        DisclosedAt = disclosedAt;
    }

    // Rule #2 (Deferred Controls) — written by the read that returns the data, never at key-render time.
    // Rule #4 — callers must only call this where data was ACTUALLY returned; a refusal is not a
    // disclosure and writes nothing (enforced by the callers, not here — this type has no way to know
    // what its caller refused).
    public static PlatformContactDisclosure Record(PlatformActorId viewer, PlatformActorId student)
        => new(PlatformContactDisclosureId.New(), viewer, student, DateTimeOffset.UtcNow);
}
