// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

public sealed record ResumeMembershipCommand(TenantId TenantId, MembershipId MembershipId, DateOnly? StudioToday = null);

public sealed class ResumeMembershipHandler
{
    private readonly IMembershipRepository _repository;
    private readonly TimeProvider _clock;

    public ResumeMembershipHandler(IMembershipRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public Task<MembershipDto> HandleAsync(ResumeMembershipCommand command, CancellationToken cancellationToken)
        => MembershipConflict.RunAsync(async () =>
        {
            var membership = await _repository.FindAsync(command.MembershipId, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("membership.not_found");
            membership.Resume(_clock.GetUtcNow(), command.StudioToday);
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return MembershipDto.From(membership);
        });
}
