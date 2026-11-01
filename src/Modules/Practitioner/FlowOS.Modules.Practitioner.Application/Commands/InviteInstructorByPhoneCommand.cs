// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Invitations;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// DEC-258 D23-L3 / D23-K6 (#7437). The caller (the Web client, which can see Scheduling) has already
// established that TargetStudioInstructorId is an unlinked, unarchived placeholder of this tenant and
// passes its name and phone; Practitioner stores the opaque Guid and cannot check it.
public sealed record InviteInstructorByPhoneCommand(
    TenantId TenantId,
    Guid TargetStudioInstructorId,
    string InviteeName,
    string Phone,
    // Absolute "https://host/invite/" — the token is appended. The host's origin is known only to the
    // Web layer (no module holds a public base URL), and the same link is what the host may copy.
    string InviteLinkBase);

// ErrorCode is null when the SMS went out. When it is set the invitation STILL exists and Token is the
// link the host can copy: failing silently, or failing without the link, is what D23-K6 forbids.
public sealed record InstructorInvitationIssued(
    InstructorInvitationId InvitationId,
    string Token,
    DateTimeOffset ExpiresAt,
    InstructorInvitationDeliveryOutcome Delivery,
    string? ErrorCode)
{
    public const string SmsUnavailable = "practitioner.instructor_invitation_sms_unavailable";
    public const string SmsSendFailed = "practitioner.instructor_invitation_sms_failed";
}

public sealed class InviteInstructorByPhoneHandler
{
    private readonly IInstructorInvitationRepository _invitations;
    private readonly IInstructorInvitationDelivery _delivery;
    private readonly TimeProvider _clock;

    public InviteInstructorByPhoneHandler(
        IInstructorInvitationRepository invitations,
        IInstructorInvitationDelivery delivery,
        TimeProvider? clock = null)
    {
        _invitations = invitations;
        _delivery = delivery;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<InstructorInvitationIssued> HandleAsync(
        InviteInstructorByPhoneCommand command,
        CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();

        var invitation = await _invitations
            .FindOpenByTargetAsync(command.TenantId, command.TargetStudioInstructorId, cancellationToken)
            .ConfigureAwait(false);

        if (invitation is null)
        {
            invitation = InstructorInvitation.Issue(
                command.TenantId, command.TargetStudioInstructorId, command.Phone, command.InviteeName, now);
            await _invitations.AddAsync(invitation, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            invitation.Reissue(command.Phone, command.InviteeName, now);
        }

        // Persisted BEFORE the send: the invitation must exist whatever the provider says, because the
        // copyable link is the fallback when it says no.
        await _invitations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var outcome = await _delivery
            .SendAsync(invitation.Phone, invitation.InviteeName, command.InviteLinkBase + invitation.Token.Value, cancellationToken)
            .ConfigureAwait(false);

        var error = outcome switch
        {
            InstructorInvitationDeliveryOutcome.Sent => null,
            InstructorInvitationDeliveryOutcome.SmsNotConfigured => InstructorInvitationIssued.SmsUnavailable,
            _ => InstructorInvitationIssued.SmsSendFailed,
        };

        return new InstructorInvitationIssued(invitation.Id, invitation.Token.Value, invitation.ExpiresAt, outcome, error);
    }
}

public sealed record RevokeInstructorInvitationCommand(TenantId TenantId, InstructorInvitationId InvitationId);

public sealed class RevokeInstructorInvitationHandler
{
    private readonly IInstructorInvitationRepository _invitations;
    private readonly TimeProvider _clock;

    public RevokeInstructorInvitationHandler(IInstructorInvitationRepository invitations, TimeProvider? clock = null)
    {
        _invitations = invitations;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(RevokeInstructorInvitationCommand command, CancellationToken cancellationToken)
    {
        var invitation = await _invitations
            .FindAsync(command.InvitationId, command.TenantId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.instructor_invitation_not_found");

        invitation.Revoke(_clock.GetUtcNow());
        await _invitations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
