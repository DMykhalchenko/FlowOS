// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// #6652 — spending the token and opening the edge is ONE SaveChanges: a failure between two transactions
// would leave a spent token and no edge. Calls TeacherStudentEdge.Open directly rather than
// EstablishTeacherEdgeHandler (which saves on its own) — a third caller of the DEC-123 point 2 path, same
// factory, same EDGE-001 guard, same TeacherEdgeEstablished. An edge that already exists is left as it is,
// including a channel the student revoked: there is no restore command, by the #5329 contract.
public sealed record AcceptTeacherStudentInvitationCommand(TeacherInvitationToken Token, PlatformActorId ActorId);

public sealed class AcceptTeacherStudentInvitationHandler
{
    private readonly ITeacherStudentInvitationRepository _invitations;
    private readonly IEdgeRepository _edges;

    public AcceptTeacherStudentInvitationHandler(ITeacherStudentInvitationRepository invitations, IEdgeRepository edges)
    {
        _invitations = invitations;
        _edges = edges;
    }

    public async Task<PlatformActorId> HandleAsync(AcceptTeacherStudentInvitationCommand command, CancellationToken cancellationToken)
    {
        var invitation = await _invitations.FindByTokenAsync(command.Token, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("relationships.invitation_not_found");

        invitation.Accept(command.ActorId, DateTimeOffset.UtcNow);

        var existing = await _edges.FindTeacherEdgeAsync(invitation.TeacherId, command.ActorId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            var edge = TeacherStudentEdge.Open(invitation.TeacherId, command.ActorId);
            await _edges.AddTeacherEdgeAsync(edge, cancellationToken).ConfigureAwait(false);
        }

        await _invitations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return invitation.TeacherId;
    }
}
