// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// DEC-417 (#9266) — a visit on the teacher's own class is redeemed against the package. ClassOwnerId is the owner of the class
// as the caller resolved it from the slot; the package is found by that same id, so a class of another owner finds nothing.
public sealed record RedeemTeacherMembershipVisitCommand(
    PlatformActorId ClassOwnerId,
    MembershipId MembershipId,
    Guid AttendanceId,
    DateOnly ClassDay);

public sealed class RedeemTeacherMembershipVisitHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _time;

    public RedeemTeacherMembershipVisitHandler(ITeacherMembershipRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public Task<TeacherMembershipDto> HandleAsync(RedeemTeacherMembershipVisitCommand command, CancellationToken cancellationToken)
        => MembershipConflict.RunAsync(async () =>
        {
            var membership = await _repository.FindAsync(command.MembershipId, command.ClassOwnerId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("membership.not_found");
            membership.TryRedeemVisit(command.AttendanceId, command.ClassOwnerId, command.ClassDay, _time.GetUtcNow());
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return TeacherMembershipDto.From(membership);
        });
}
