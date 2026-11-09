// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Commands;

public sealed record CreateClientCommand(TenantId TenantId, string FirstName, string LastName, string? Email, string? Phone, bool GdprConsentGiven = false, bool LastNameOptional = false, ClientOrigin Origin = ClientOrigin.Manual);

public sealed class CreateClientHandler
{
    private readonly IClientRepository _repository;

    public CreateClientHandler(IClientRepository repository) => _repository = repository;

    public async Task<ClientDto> HandleAsync(CreateClientCommand command, CancellationToken cancellationToken)
    {
        var client = Client.Create(command.TenantId, command.FirstName, command.LastName, command.Email, command.Phone, command.GdprConsentGiven, command.LastNameOptional, origin: command.Origin);
        await _repository.AddAsync(client, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ClientDto.From(client);
    }
}
