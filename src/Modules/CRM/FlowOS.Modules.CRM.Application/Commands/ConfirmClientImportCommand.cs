// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using ContactEmail = FlowOS.BuildingBlocks.Domain.Contact.Email;

namespace FlowOS.Modules.CRM.Application.Commands;

// Google v2 G1 (#10255) — one accepted draft. The host reviewed the row, so what is created is what the review showed, after any
// correction the host typed there; nothing here re-reads the file.
// MergeIntoClientId is the host's «Обʼєднати»: no new student, the existing one gets the contact fields it lacks. «Пропустити» is simply a row that is not sent.
public sealed record ClientImportConfirmRow(int RowNumber, string FirstName, string LastName, string? Email, string? Phone, Guid? MergeIntoClientId = null);

public sealed record ConfirmClientImportCommand(TenantId TenantId, IReadOnlyList<ClientImportConfirmRow> Rows);

public sealed record ClientImportConfirmRowResult
{
    public required int RowNumber { get; init; }
    public ClientDto? Created { get; private init; }
    public string? Error { get; private init; }

    public static ClientImportConfirmRowResult Success(int rowNumber, ClientDto dto) => new() { RowNumber = rowNumber, Created = dto };

    public static ClientImportConfirmRowResult Failure(int rowNumber, string error) => new() { RowNumber = rowNumber, Error = error };
}

// Each row is created by the same CreateClientHandler a typed-in student goes through, so every guard fires identically; the only
// difference is the origin, «імпорт». One row failing must not undo or block the rows the host already accepted (the #4335 rule), and the
// failure is reported against its row number, not as an anonymous batch error.
public sealed class ConfirmClientImportHandler
{
    private readonly CreateClientHandler _create;
    private readonly IClientRepository _clients;

    public ConfirmClientImportHandler(CreateClientHandler create, IClientRepository clients)
    {
        _create = create;
        _clients = clients;
    }

    public async Task<IReadOnlyList<ClientImportConfirmRowResult>> HandleAsync(
        ConfirmClientImportCommand command, CancellationToken cancellationToken)
    {
        var results = new List<ClientImportConfirmRowResult>(command.Rows.Count);

        foreach (var row in command.Rows)
        {
            try
            {
                if (row.MergeIntoClientId is { } existingId)
                {
                    var existing = await _clients.FindAsync(new ClientId(existingId), command.TenantId, cancellationToken).ConfigureAwait(false)
                        ?? throw new InvalidOperationException(DomainErrorCodes.Crm.ClientNotFound);
                    existing.FillEmptyContact(row.Email, row.Phone);
                    await _clients.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    results.Add(ClientImportConfirmRowResult.Success(row.RowNumber, ClientDto.From(existing)));
                    continue;
                }

                // A repeated import is idempotent (#7485): the review offers «Обʼєднати» for a contact the space already has, so a row that arrives here WITHOUT the merge and with an e-mail the space already holds
                // (a second press, a second tab, a file read twice) is refused, never created again. The phone has its own guard in CreateClientHandler.
                if (!string.IsNullOrWhiteSpace(row.Email))
                {
                    var email = ContactEmail.TryCreate(row.Email, out var parsed) ? parsed.Value : row.Email.Trim();
                    if (await _clients.FindByEmailAsync(command.TenantId, email, cancellationToken).ConfigureAwait(false) is not null)
                        throw new InvalidOperationException(DomainErrorCodes.Crm.ImportEmailExists);
                }

                var dto = await _create.HandleAsync(
                    new CreateClientCommand(
                        command.TenantId, row.FirstName, row.LastName, row.Email, row.Phone,
                        GdprConsentGiven: true, LastNameOptional: true, ClientOrigin.Import),
                    cancellationToken).ConfigureAwait(false);
                results.Add(ClientImportConfirmRowResult.Success(row.RowNumber, dto));
            }
            catch (InvalidOperationException ex)
            {
                results.Add(ClientImportConfirmRowResult.Failure(row.RowNumber, ex.Message));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                results.Add(ClientImportConfirmRowResult.Failure(row.RowNumber, DomainErrorCodes.Crm.ImportRowNotCreated));
            }
        }

        return results;
    }
}
