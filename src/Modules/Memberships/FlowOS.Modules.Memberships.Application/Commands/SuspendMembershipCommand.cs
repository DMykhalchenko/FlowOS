// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// StudioToday: the studio's calendar day (#3066); a membership with a pause allowance (DEC-418) needs it, one without ignores it.
public sealed record SuspendMembershipCommand(TenantId TenantId, MembershipId MembershipId, string ReasonCode, DateOnly? StudioToday = null);

public sealed class SuspendMembershipHandler
{
    private readonly IMembershipRepository _repository;
    private readonly TimeProvider _clock;

    public SuspendMembershipHandler(IMembershipRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public Task<MembershipDto> HandleAsync(SuspendMembershipCommand command, CancellationToken cancellationToken)
        => MembershipConflict.RunAsync(async () =>
        {
            var membership = await _repository.FindAsync(command.MembershipId, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("membership.not_found");
            membership.Suspend(command.ReasonCode, command.StudioToday, _clock.GetUtcNow());
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return MembershipDto.From(membership);
        });
}
