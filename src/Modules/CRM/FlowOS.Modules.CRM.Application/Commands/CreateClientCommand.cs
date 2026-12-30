// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Commands;

public sealed record CreateClientCommand(TenantId TenantId, string FirstName, string LastName, string? Email, string? Phone, bool GdprConsentGiven = false, bool LastNameOptional = false, ClientOrigin Origin = ClientOrigin.Manual, PlatformActorId? GuardianActorId = null);

public sealed class CreateClientHandler
{
    private readonly IClientRepository _repository;

    public CreateClientHandler(IClientRepository repository) => _repository = repository;

    // #7486, DEC-277 item 5 (D27-S5) — the phone rule. A phone that already belongs to a client of this space is refused, not turned into a second record: the host is
    // pointed at the merge instead. The host's own view is used (every record, a typed unconfirmed phone too) because a duplicate is a duplicate whoever proved the number.
    // A missing phone stays legal (INV-CRM-003). Resolving a person at a door that holds proof of the phone is a different path and unchanged (ResolveOrCreateUnlinkedClientHandler).
    // The check is the application's: an aggregate cannot see its siblings, and no unique index backs it yet (it waits for the census of duplicates already stored).
    public async Task<ClientDto> HandleAsync(CreateClientCommand command, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(command.Phone)
            && (await _repository.FindByPhoneAsync(command.TenantId, command.Phone, cancellationToken).ConfigureAwait(false)).Count > 0)
        {
            throw new InvalidOperationException(DomainErrorCodes.Crm.ClientPhoneDuplicate);
        }

        var client = Client.Create(command.TenantId, command.FirstName, command.LastName, command.Email, command.Phone, command.GdprConsentGiven, command.LastNameOptional, origin: command.Origin, guardian: command.GuardianActorId);
        await _repository.AddAsync(client, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ClientDto.From(client);
    }
}
