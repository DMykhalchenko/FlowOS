// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

public sealed record UpdateMembershipCommand(
    TenantId TenantId,
    MembershipId MembershipId,
    string PlanName,
    int Visits,
    bool IsUnlimited,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil);

public sealed class UpdateMembershipHandler
{
    private readonly IMembershipRepository _repository;
    public UpdateMembershipHandler(IMembershipRepository repository) => _repository = repository;

    public Task<MembershipDto> HandleAsync(UpdateMembershipCommand command, CancellationToken cancellationToken)
        => MembershipConflict.RunAsync(async () =>
        {
            var membership = await _repository.FindAsync(command.MembershipId, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("membership.not_found");

            membership.UpdateDetails(
                command.PlanName, command.Visits, command.IsUnlimited, command.ValidFrom, command.ValidUntil);

            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return MembershipDto.From(membership);
        });
}
