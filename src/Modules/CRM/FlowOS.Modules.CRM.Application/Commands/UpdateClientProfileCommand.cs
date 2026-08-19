// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Commands;

public sealed record UpdateClientProfileCommand(
    TenantId TenantId,
    ClientId ClientId,
    string FirstName,
    string LastName,
    string Email,
    string? Phone);

public sealed class UpdateClientProfileHandler
{
    private readonly IClientRepository _repository;

    public UpdateClientProfileHandler(IClientRepository repository) => _repository = repository;

    public async Task<ClientDto> HandleAsync(UpdateClientProfileCommand command, CancellationToken cancellationToken)
    {
        var client = await _repository.FindAsync(command.ClientId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (client is null)
            throw new InvalidOperationException("crm.client_not_found");

        client.UpdateProfile(command.FirstName, command.LastName, command.Email, command.Phone);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ClientDto.From(client);
    }
}
