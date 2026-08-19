// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

public sealed record CreateMembershipCommand(
    TenantId TenantId,
    MembershipClientId ClientId,
    string PlanName,
    int Visits,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    bool IsUnlimited = false);

public sealed class CreateMembershipHandler
{
    private readonly IMembershipRepository _repository;
    public CreateMembershipHandler(IMembershipRepository repository) => _repository = repository;

    public async Task<MembershipDto> HandleAsync(CreateMembershipCommand command, CancellationToken cancellationToken)
    {
        var membership = Membership.Create(
            command.TenantId, command.ClientId, command.PlanName,
            command.Visits, command.ValidFrom, command.ValidUntil, command.IsUnlimited);
        await _repository.AddAsync(membership, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return MembershipDto.From(membership);
    }
}
