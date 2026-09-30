// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Commands;

// #6664. Internal sweep — no public command, so it carries no actor.
public sealed record ScrubLapsedTeacherStudentInvitationsCommand(
    DateTimeOffset Now, int BatchSize = ScrubLapsedTeacherStudentInvitationsCommand.DefaultBatchSize)
{
    public const int DefaultBatchSize = 200;
}

// Accept and Revoke scrub the invitee's name and contact, but an invitation nobody answered stays Pending
// and would keep them indefinitely.
public sealed class ScrubLapsedTeacherStudentInvitationsHandler
{
    private readonly ITeacherStudentInvitationRepository _invitations;

    public ScrubLapsedTeacherStudentInvitationsHandler(ITeacherStudentInvitationRepository invitations)
        => _invitations = invitations;

    // One save for the batch: unlike an expiry, nothing can race a lapsed row into a different state —
    // Accept refuses past expiry and Revoke scrubs to the same result. Returns how many rows were scrubbed.
    public async Task<int> HandleAsync(ScrubLapsedTeacherStudentInvitationsCommand command, CancellationToken cancellationToken)
    {
        var cutoff = command.Now - TeacherStudentInvitation.ExpiredRetention;
        var lapsed = await _invitations
            .GetLapsedHoldingPersonalDataAsync(cutoff, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);

        var scrubbed = lapsed.Count(invitation => invitation.ScrubIfLapsed(command.Now));
        if (scrubbed > 0)
            await _invitations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return scrubbed;
    }
}
