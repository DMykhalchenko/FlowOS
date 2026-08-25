// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Scheduling.Domain.Entities;

public sealed class StudioInstructor : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public StudioInstructorId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public string DisplayName { get; private set; } = string.Empty;
    // DEC-032: opt-in consent binding — null until the practitioner accepts a StudioCollaboration.
    public PlatformActorId? LinkedActorId { get; private set; }
    // #3336 — set only at Create; the roster canon (docs/ui/pages/practitioner/instructors/spec.md)
    // deliberately exposes no rename/delete/update command for this aggregate, so there is no edit path
    // to change it later. A /media/{ref}, same convention as Hall.PhotoUrl.
    public string? AvatarUrl { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    private StudioInstructor() { }

    private StudioInstructor(StudioInstructorId id, TenantId tenantId, string displayName, string? avatarUrl)
    {
        Id = id;
        TenantId = tenantId;
        DisplayName = displayName;
        AvatarUrl = avatarUrl;
    }

    public static StudioInstructor Create(TenantId tenantId, string displayName, string? avatarUrl = null)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            throw new InvalidOperationException("scheduling.instructor_display_name_required");

        if (displayName.Length > 120)
            throw new InvalidOperationException("scheduling.instructor_display_name_too_long");

        var instructor = new StudioInstructor(
            StudioInstructorId.New(), tenantId, displayName.Trim(), avatarUrl?.Trim());
        instructor.AddDomainEvent(new StudioInstructorCreated(tenantId, instructor.Id, DateTimeOffset.UtcNow));

        return instructor;
    }

    // DEC-032: called when the practitioner consents (accepts StudioCollaboration with scheduling grant).
    public void LinkActor(PlatformActorId actorId)
    {
        if (actorId.Value == Guid.Empty)
            throw new InvalidOperationException("scheduling.instructor_actor_id_invalid");

        if (LinkedActorId.HasValue)
            throw new InvalidOperationException("scheduling.instructor_already_linked");

        LinkedActorId = actorId;
        AddDomainEvent(new InstructorActorLinked(TenantId, Id, actorId, DateTimeOffset.UtcNow));
    }

    // #4390 — the mirror of LinkActor: called when the linked practitioner's StudioCollaboration ends
    // (CollaborationEnded), so a departed teacher stops being selectable/bookable on the create-class
    // form. Throws rather than no-ops when nothing is linked — the CALLER (the outbox handler) owns
    // redelivery idempotency by checking LinkedActorId first, the same shape ClaimSlotHandler/
    // CollaborationActivatedInstructorRosterHandler already use for THEIR idempotency, rather than this
    // method silently swallowing a caller bug that asks it to unlink a row that was never linked.
    public void Unlink()
    {
        if (!LinkedActorId.HasValue)
            throw new InvalidOperationException("scheduling.instructor_not_linked");

        var unlinkedActorId = LinkedActorId.Value;
        LinkedActorId = null;
        AddDomainEvent(new InstructorActorUnlinked(TenantId, Id, unlinkedActorId, DateTimeOffset.UtcNow));
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
