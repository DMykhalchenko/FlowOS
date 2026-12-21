// SPDX-License-Identifier: Apache-2.0
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Web.People;
using FlowOS.Web.Profile;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.CRM;

public interface ICrmAdminClient
{
    Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken);
    // #2540 — the read behind the «Клієнти» feed cell: who JOINED in this window. Distinct from
    // SearchClientsAsync, which answers "does this name exist" and requires you to already know it.
    Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    // #6245 — email is optional here (unlike the full Create-client admin page), so a picker's inline
    // create can honour #6123's name-only minimal-contact rule without forcing an email prompt mid-pick.
    Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string? email, string? phone, CancellationToken cancellationToken);
    // #9445 — «Додати учня»: the surname is optional there (the board's «Прізвище · необовʼязково»), and a phone OR an e-mail is enough.
    // A default member, so the many test doubles of this interface need no change; CrmAdminClient overrides it with the real create.
    Task<ClientDto> AddStudentAsync(TenantId tenantId, string firstName, string? lastName, string? email, string? phone, CancellationToken cancellationToken)
        => CreateClientAsync(tenantId, firstName, lastName ?? string.Empty, email, phone, cancellationToken);

    // Google v2 G1 (#10255) — the student import: one reader for a pasted table, a CSV and a Google Contacts CSV, and the confirm that creates each accepted row (or merges it into the student the space has).
    // Default members, like AddStudentAsync, so the test doubles of this interface need no change.
    Task<FlowOS.Modules.CRM.Application.Commands.ClientImportResult> ParseClientImportAsync(TenantId tenantId, string rawInput, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    Task<IReadOnlyList<FlowOS.Modules.CRM.Application.Commands.ClientImportConfirmRowResult>> ConfirmClientImportAsync(
        TenantId tenantId, IReadOnlyList<FlowOS.Modules.CRM.Application.Commands.ClientImportConfirmRow> rows, CancellationToken cancellationToken)
        => throw new NotSupportedException();
    // #6365 — a visitor who gives no personal data at all, not even a name. `displayLabel` is an
    // optional, non-identifying roster tag (e.g. "Гість 1"); unlike CreateClientAsync above, no
    // first/last name is collected or required.
    Task<ClientDto> CreateAnonymousVisitorAsync(TenantId tenantId, string? displayLabel, CancellationToken cancellationToken);
    Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken);
    Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task<ClientDto> ReactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken);
    // #7486 layer 9 (D52-X15) — the cards the host may fold this one into, and the fold itself. Who may (owner / administrator) is the
    // caller's check (IClientNoteAccess), asked again at the moment of the merge; the moves onto the survivor follow ClientsMerged.
    Task<MergeCandidates> GetMergeCandidatesAsync(TenantId tenantId, Guid startedFrom, string? searchTerm, CancellationToken cancellationToken);
    Task<ClientDto> MergeClientsAsync(TenantId tenantId, Guid survivorId, Guid retiredId, CancellationToken cancellationToken);

    // #2168 — issues (or re-returns) the invitation token for a client with no account. The Web layer turns
    // it into a link; the domain refuses an erased, blocked, or already-linked client.
    Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);

    // #2659 — the studio-local client a platform actor IS, if any. Notification delivery is keyed to this
    // (`client:<id>`), not to the actor, so a preference written against the actor could never be found.
    Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken);

    // #2659 — every studio this person is a client of, with the client id each studio knows them by. A student
    // holds no tenant claim, so this is the only way to find the studios whose notifications concern them.
    // #3868 — carries the studio's own name, not just its id: a delivery row naming "this studio" needs
    // something to name it WITH.
    Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken);
}
