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
    // #3336 — set at Create. A /media/{ref}, same convention as Hall.PhotoUrl.
    public string? AvatarUrl { get; private set; }
    // DEC-258 D23-K4 — the working contact of a leader without an account (canonical AccountPhoneKey form). Kept while the instructor is active, cleared by Archive.
    public string? Phone { get; private set; }
    // DEC-258 D23-K3 — an archived instructor leaves the lists and the choice of a leader; past classes keep the name.
    public bool IsArchived { get; private set; }
    public bool IsAnonymised { get; private set; }
    // DEC-254 D21-N3 / DEC-258 D23-L2 — the host turns an instructor on for «Викладачі» of the public page; off by default (DEC-238 item 9). The public read of «Викладачі» lists an unlinked instructor only when it is on (#7406).
    public bool ShowOnPublicPage { get; private set; }

    public const string AnonymisedDisplayName = "—";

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

    // DEC-258 D23-L2 — the host edits the name and the phone of an instructor; a linked row is a person's own profile (D23-L5) and an archived one is closed.
    public void UpdateDetails(string displayName, string? phone, DateTimeOffset nowUtc)
    {
        EnsureEditable();

        if (string.IsNullOrWhiteSpace(displayName))
            throw new InvalidOperationException("scheduling.instructor_display_name_required");

        if (displayName.Trim().Length > 120)
            throw new InvalidOperationException("scheduling.instructor_display_name_too_long");

        string? canonicalPhone = null;
        if (!string.IsNullOrWhiteSpace(phone))
        {
            if (!AccountPhoneKey.TryCreate(phone, out var key))
                throw new InvalidOperationException("scheduling.instructor_phone_invalid");

            canonicalPhone = key.Value;
        }

        DisplayName = displayName.Trim();
        Phone = canonicalPhone;
        AddDomainEvent(new StudioInstructorUpdated(TenantId, Id, nowUtc));
    }

    public void SetShowOnPublicPage(bool show, DateTimeOffset nowUtc)
    {
        EnsureEditable();

        if (ShowOnPublicPage == show)
            return;

        ShowOnPublicPage = show;
        AddDomainEvent(new StudioInstructorUpdated(TenantId, Id, nowUtc));
    }

    // DEC-258 D23-L4 — an archive, not a hard delete. The caller (application layer) has already refused while future classes remain: that is a cross-aggregate
    // read. The phone is deleted here; the name stays so past classes keep it.
    public void Archive(DateTimeOffset nowUtc)
    {
        if (LinkedActorId.HasValue)
            throw new InvalidOperationException("scheduling.instructor_archive_requires_unlinked");

        if (IsArchived)
            throw new InvalidOperationException("scheduling.instructor_already_archived");

        IsArchived = true;
        ShowOnPublicPage = false;
        Phone = null;
        AddDomainEvent(new StudioInstructorArchived(TenantId, Id, nowUtc));
    }

    // DEC-258 D23-L4 — at the person's request the name in the history is anonymised. Only an archived row: an active one is still on the lists.
    public void Anonymise(DateTimeOffset nowUtc)
    {
        if (!IsArchived)
            throw new InvalidOperationException("scheduling.instructor_anonymise_requires_archived");

        if (IsAnonymised)
            throw new InvalidOperationException("scheduling.instructor_already_anonymised");

        DisplayName = AnonymisedDisplayName;
        AvatarUrl = null;
        IsAnonymised = true;
        AddDomainEvent(new StudioInstructorAnonymised(TenantId, Id, nowUtc));
    }

    public void EnsureEditable()
    {
        if (LinkedActorId.HasValue)
            throw new InvalidOperationException("scheduling.instructor_linked_not_editable");

        if (IsArchived)
            throw new InvalidOperationException("scheduling.instructor_archived");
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
