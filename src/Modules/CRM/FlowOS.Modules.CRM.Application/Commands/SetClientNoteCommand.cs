// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Commands;

public sealed record SetClientNoteCommand(TenantId TenantId, ClientId ClientId, string? Note);

public sealed class SetClientNoteHandler
{
    private readonly IClientRepository _repository;

    public SetClientNoteHandler(IClientRepository repository) => _repository = repository;

    public async Task<ClientDto> HandleAsync(SetClientNoteCommand command, CancellationToken cancellationToken)
    {
        var client = await _repository.FindAsync(command.ClientId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("crm.client_not_found");

        client.SetNote(command.Note);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ClientDto.From(client);
    }
}
