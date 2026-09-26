// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;

namespace FlowOS.Modules.CRM.Application.Commands;

public sealed record CreateAnonymousVisitorCommand(TenantId TenantId, string? DisplayLabel = null);

public sealed class CreateAnonymousVisitorHandler
{
    private readonly IClientRepository _repository;

    public CreateAnonymousVisitorHandler(IClientRepository repository) => _repository = repository;

    public async Task<ClientDto> HandleAsync(CreateAnonymousVisitorCommand command, CancellationToken cancellationToken)
    {
        var client = Client.CreateAnonymousVisitor(command.TenantId, command.DisplayLabel);
        await _repository.AddAsync(client, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ClientDto.From(client);
    }
}
