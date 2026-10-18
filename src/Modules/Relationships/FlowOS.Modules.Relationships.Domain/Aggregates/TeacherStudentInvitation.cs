// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// #6652 — a teacher's personal invitation to one named person. Platform-owned by the teacher (DEC-011 (only its InstructorAssignment part is DEC-031's)): a
// studio-less teacher has no tenant, so this cannot be ITenantOwned, and it deliberately creates no CRM
// Client (DEC-097 keeps the studio client list and the platform graph apart). Accepting it opens the
// teacher→student edge — the DEC-123 point 2 named exception, a relationship formed outside any booking.
//
// The contact is only the teacher's recognition label and dedupe key; it is NOT a credential and gates
// nothing (the token does). Name and contact are scrubbed once the invitation is spent, and never appear on
// an event, because outbox payloads are persisted.
public sealed class TeacherStudentInvitation : IPlatformOwned, IHasDomainEvents
{
    public const int MaxNameLength = 80;

    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);

    // How long past expiry the teacher can still recognise a lapsed invitation by name before the sweep scrubs it (#6664).
    public static readonly TimeSpan ExpiredRetention = TimeSpan.FromDays(7);

    private readonly List<object> _events = [];

    public TeacherStudentInvitationId Id { get; private set; }
    public PlatformActorId ActorId => TeacherId;
    public PlatformActorId TeacherId { get; private set; }
    public TeacherInvitationToken Token { get; private set; }
    public string? InviteeName { get; private set; }
    public string? Contact { get; private set; }
    public TeacherStudentInvitationStatus Status { get; private set; } = TeacherStudentInvitationStatus.Pending;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }
    public PlatformActorId? AcceptedBy { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    private TeacherStudentInvitation() { }

    public static TeacherStudentInvitation Issue(PlatformActorId teacherId, string? name, string? contact, DateTimeOffset now)
    {
        var trimmedName = name?.Trim();
        if (string.IsNullOrEmpty(trimmedName))
            throw new InvalidOperationException("relationships.invitee_name_required");
        if (trimmedName.Length > MaxNameLength)
            throw new InvalidOperationException("relationships.invitee_name_too_long");

        var normalizedContact = NormalizeContact(contact);

        var invitation = new TeacherStudentInvitation
        {
            Id = TeacherStudentInvitationId.New(),
            TeacherId = teacherId,
            Token = TeacherInvitationToken.New(),
            InviteeName = trimmedName,
            Contact = normalizedContact,
            CreatedAt = now,
            ExpiresAt = now + Lifetime,
        };

        invitation._events.Add(new TeacherStudentInvited(invitation.Id, teacherId, invitation.ExpiresAt, now));
        return invitation;
    }

    // The dedupe key: the same person re-invited by the same teacher gets the same live link.
    public static string NormalizeContact(string? contact)
    {
        if (string.IsNullOrWhiteSpace(contact))
            throw new InvalidOperationException("relationships.invitee_contact_required");

        if (Email.TryCreate(contact, out var email))
            return email.Value;
        if (PhoneNumber.TryCreate(contact, out var phone))
            return phone.Value;

        throw new InvalidOperationException("relationships.invitee_contact_invalid");
    }

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    public bool CanBeAccepted(DateTimeOffset now)
        => Status == TeacherStudentInvitationStatus.Pending && !IsExpired(now);

    public void Accept(PlatformActorId actorId, DateTimeOffset now)
    {
        // Idempotent for the same person: a double-submitted registration must not read as "used by someone else".
        if (Status == TeacherStudentInvitationStatus.Accepted && AcceptedBy == actorId)
            return;

        // EDGE-001 analogue, checked before the token is spent so a teacher opening their own link burns nothing.
        if (actorId == TeacherId)
            throw new InvalidOperationException("relationships.self_edge_forbidden");

        if (Status == TeacherStudentInvitationStatus.Accepted)
            throw new InvalidOperationException("relationships.invitation_already_accepted");
        if (Status == TeacherStudentInvitationStatus.Revoked)
            throw new InvalidOperationException("relationships.invitation_revoked");
        if (IsExpired(now))
            throw new InvalidOperationException("relationships.invitation_expired");

        Status = TeacherStudentInvitationStatus.Accepted;
        AcceptedAt = now;
        AcceptedBy = actorId;
        Scrub();

        _events.Add(new TeacherStudentInvitationAccepted(Id, TeacherId, actorId, now));
    }

    public void Revoke(DateTimeOffset now)
    {
        if (Status == TeacherStudentInvitationStatus.Revoked)
            return;
        if (Status == TeacherStudentInvitationStatus.Accepted)
            throw new InvalidOperationException("relationships.invitation_already_accepted");

        Status = TeacherStudentInvitationStatus.Revoked;
        Scrub();

        _events.Add(new TeacherStudentInvitationRevoked(Id, TeacherId, now));
    }

    // #6664 — a Pending invitation that lapsed is never Accepted or Revoked, so nothing else would ever scrub it.
    // Status stays Pending (it never resolved); it is already unreachable — CanBeAccepted is false past expiry.
    // Idempotent, and returns whether it changed anything.
    public bool ScrubIfLapsed(DateTimeOffset now)
    {
        if (Status != TeacherStudentInvitationStatus.Pending || now < ExpiresAt + ExpiredRetention)
            return false;
        if (InviteeName is null && Contact is null)
            return false;

        Scrub();
        return true;
    }

    private void Scrub()
    {
        InviteeName = null;
        Contact = null;
    }
}
