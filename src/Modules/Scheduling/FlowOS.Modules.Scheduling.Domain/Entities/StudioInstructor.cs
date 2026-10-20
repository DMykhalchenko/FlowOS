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

    // #4750 — a scoped exception to DEC #3335's no-delete stance: an unlinked placeholder (never
    // consent-linked via LinkActor) may be removed outright. A linked row is a real, consented person
    // (DEC-032) and refusing here is the aggregate's own invariant; whether the row is still referenced
    // by a ScheduleSlot is a cross-aggregate check the caller (application layer) owns,
    // the same division ClaimSlotHandler's idempotency check uses. This is a hard delete, unlike
    // ScheduleSlot.Cancel's soft status transition — a placeholder identity carries no occurrence history
    // worth preserving, so there is nothing a Cancelled-style status would retain.
    public void MarkDeleted()
    {
        if (LinkedActorId.HasValue)
            throw new InvalidOperationException("scheduling.instructor_delete_requires_unlinked");

        AddDomainEvent(new StudioInstructorDeleted(TenantId, Id, DateTimeOffset.UtcNow));
    }

    // DEC-254 D21-N3 — an instructor without a linked account cannot be a slot ORGANISER (DEC-249) nor the
    // SENDER of a hosting request (SlotHostingRequest, DEC-249 D21-K1, not built yet). Both refusals share one
    // precondition: the organiser is a known platform actor (SlotOrganizer.Self carries a PlatformActorId) and
    // a hosting request is sent by a teacher choosing HostStudio — an unlinked row names no such actor, so it
    // can reach neither path. The capability IS the linked actor: the future organiser / hosting-request code
    // consults CanOrganise (or calls EnsureCanOrganise) rather than guessing eligibility from the row.
    public bool CanOrganise => LinkedActorId.HasValue;

    public void EnsureCanOrganise()
    {
        if (!CanOrganise)
            throw new InvalidOperationException("scheduling.instructor_unlinked_cannot_organise");
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
