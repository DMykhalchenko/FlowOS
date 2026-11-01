// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Events;

namespace FlowOS.Modules.Practitioner.Domain.Invitations;

// DEC-258 D23-L3 / D23-K6 (#7437) — the invitation of an instructor WITHOUT an account, by a phone number.
//
// StudioCollaboration (#4456) designates an existing placeholder but only for a person who already has a
// practitioner profile. This is the other door: the host knows a name and a phone, the person has no
// account, and the link by SMS is how they arrive. It targets the StudioInstructor placeholder by a raw
// Guid (Practitioner cannot reference Scheduling) and never touches it: on acceptance the application
// layer opens a StudioCollaboration carrying the same TargetStudioInstructorId, and the existing
// CollaborationActivated roster handler links the account to the placeholder — so the classes the
// placeholder already holds stay with the person (DEC-254 item 5, DEC-032 consent).
//
// Delivery is NOT modelled here: whether an SMS key exists is the stand's business, and the invitation
// must exist either way, because the host's fallback is the link itself (D23-K6).
public sealed class InstructorInvitation : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    // Long enough to be answered after a weekend, short enough that a link pasted into a group chat two
    // months ago is no longer a way onto a roster. Same figure as the client invitation.
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);

    public InstructorInvitationId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    // Opaque designation of the Scheduling StudioInstructor placeholder this invitation is for.
    public Guid TargetStudioInstructorId { get; private set; }
    // Canonical AccountPhoneKey value ('+' and digits).
    public string Phone { get; private set; } = string.Empty;
    // The placeholder's name at the moment of issue — what the new practitioner profile is called if the
    // person arrives with none. Practitioner cannot read it from Scheduling.
    public string InviteeName { get; private set; } = string.Empty;
    public InstructorInvitationToken Token { get; private set; }
    public InstructorInvitationStatus Status { get; private set; } = InstructorInvitationStatus.Pending;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    private InstructorInvitation() { }

    public static InstructorInvitation Issue(
        TenantId tenantId, Guid targetStudioInstructorId, string phone, string inviteeName, DateTimeOffset now)
    {
        if (targetStudioInstructorId == Guid.Empty)
            throw new InvalidOperationException("practitioner.instructor_invitation_target_required");

        if (string.IsNullOrWhiteSpace(inviteeName))
            throw new InvalidOperationException("practitioner.instructor_invitation_name_required");

        if (!AccountPhoneKey.TryCreate(phone, out var key))
            throw new InvalidOperationException("practitioner.instructor_invitation_phone_invalid");

        var invitation = new InstructorInvitation
        {
            Id = InstructorInvitationId.New(),
            TenantId = tenantId,
            TargetStudioInstructorId = targetStudioInstructorId,
            Phone = key.Value,
            InviteeName = inviteeName.Trim(),
            Token = InstructorInvitationToken.New(),
            Status = InstructorInvitationStatus.Pending,
            CreatedAt = now,
            ExpiresAt = now + Lifetime,
        };

        invitation._events.Add(new InstructorInvited(
            tenantId, invitation.Id, targetStudioInstructorId, invitation.ExpiresAt, now));
        return invitation;
    }

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    public bool CanBeAccepted(DateTimeOffset now)
        => Status == InstructorInvitationStatus.Pending && !IsExpired(now);

    // "An invitation can be repeated" — the host presses «Запросити» again, for an invitation that is
    // still pending or has lapsed. The token is replaced, so a link already sent stops working: a repeat
    // that left the old link alive would be a second door, not a second attempt. The phone may change
    // (the host corrected a typo), which is why it is an argument and not frozen at Issue.
    public void Reissue(string phone, string inviteeName, DateTimeOffset now)
    {
        if (Status == InstructorInvitationStatus.Accepted)
            throw new InvalidOperationException("practitioner.instructor_invitation_already_accepted");

        if (!AccountPhoneKey.TryCreate(phone, out var key))
            throw new InvalidOperationException("practitioner.instructor_invitation_phone_invalid");

        if (string.IsNullOrWhiteSpace(inviteeName))
            throw new InvalidOperationException("practitioner.instructor_invitation_name_required");

        Phone = key.Value;
        InviteeName = inviteeName.Trim();
        Token = InstructorInvitationToken.New();
        Status = InstructorInvitationStatus.Pending;
        CreatedAt = now;
        ExpiresAt = now + Lifetime;

        _events.Add(new InstructorInvited(TenantId, Id, TargetStudioInstructorId, ExpiresAt, now));
    }

    // Marks the invitation spent. Linking the account to the placeholder is the application layer's job
    // (it opens the StudioCollaboration in the same SaveChanges); this method owns only the guard.
    public void Accept(PlatformActorId actorId, DateTimeOffset now)
    {
        EnsureAcceptable(now);

        Status = InstructorInvitationStatus.Accepted;
        AcceptedAt = now;

        _events.Add(new InstructorInvitationAccepted(TenantId, Id, TargetStudioInstructorId, actorId, now));
    }

    // Exposed so a caller can learn the TRUE state before it checks anything else: an already-spent or
    // revoked link must not be reported as some other refusal.
    public void EnsureAcceptable(DateTimeOffset now)
    {
        if (Status == InstructorInvitationStatus.Accepted)
            throw new InvalidOperationException("practitioner.instructor_invitation_already_accepted");
        if (Status == InstructorInvitationStatus.Revoked)
            throw new InvalidOperationException("practitioner.instructor_invitation_revoked");
        if (IsExpired(now))
            throw new InvalidOperationException("practitioner.instructor_invitation_expired");
    }

    public void Revoke(DateTimeOffset now)
    {
        if (Status == InstructorInvitationStatus.Revoked)
            return;
        if (Status == InstructorInvitationStatus.Accepted)
            throw new InvalidOperationException("practitioner.instructor_invitation_already_accepted");

        Status = InstructorInvitationStatus.Revoked;
        _events.Add(new InstructorInvitationRevoked(TenantId, Id, TargetStudioInstructorId, now));
    }
}
