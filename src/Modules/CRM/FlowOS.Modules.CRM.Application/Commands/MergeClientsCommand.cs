// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Commands;

// #7486 / DEC-277 item 5 — the host folds one client of the space into another. Both are read by (id, tenant), so a
// client of another space reads as «not found». Who may do it (owner / administrator) is the caller's policy.
public sealed record MergeClientsCommand(TenantId TenantId, ClientId SurvivorId, ClientId RetiredId);

public sealed class MergeClientsHandler
{
    private readonly IClientRepository _repository;
    private readonly TimeProvider _clock;

    public MergeClientsHandler(IClientRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<ClientDto> HandleAsync(MergeClientsCommand command, CancellationToken cancellationToken)
    {
        var survivor = await _repository.FindAsync(command.SurvivorId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("crm.client_not_found");
        var retired = await _repository.FindAsync(command.RetiredId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("crm.client_not_found");

        survivor.MergeFrom(retired, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ClientDto.From(survivor);
    }
}
