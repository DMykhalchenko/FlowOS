// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Commands;

public sealed record EraseClientDataCommand(TenantId TenantId, ClientId ClientId);

public sealed class EraseClientDataHandler
{
    private readonly IClientRepository _repository;
    private readonly TimeProvider _clock;

    public EraseClientDataHandler(IClientRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<ClientDto> HandleAsync(EraseClientDataCommand command, CancellationToken cancellationToken)
    {
        var client = await _repository.FindAsync(command.ClientId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("crm.client_not_found");

        client.Erase(_clock.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ClientDto.From(client);
    }
}
