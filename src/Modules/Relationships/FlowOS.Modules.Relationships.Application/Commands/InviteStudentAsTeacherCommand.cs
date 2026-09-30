// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// #6652 — a teacher's personal invitation. Re-inviting the same contact returns the SAME live link: two
// valid keys to one door, neither revocable by mistake, is not a richer feature.
public sealed record InviteStudentAsTeacherCommand(PlatformActorId TeacherId, string? Name, string? Contact);

public sealed class InviteStudentAsTeacherHandler
{
    private readonly ITeacherStudentInvitationRepository _invitations;

    public InviteStudentAsTeacherHandler(ITeacherStudentInvitationRepository invitations) => _invitations = invitations;

    public async Task<TeacherInvitationToken> HandleAsync(InviteStudentAsTeacherCommand command, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var contact = TeacherStudentInvitation.NormalizeContact(command.Contact);

        var existing = await _invitations
            .FindPendingForContactAsync(command.TeacherId, contact, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null && existing.CanBeAccepted(now))
            return existing.Token;

        var invitation = TeacherStudentInvitation.Issue(command.TeacherId, command.Name, contact, now);
        await _invitations.AddAsync(invitation, cancellationToken).ConfigureAwait(false);
        await _invitations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return invitation.Token;
    }
}
