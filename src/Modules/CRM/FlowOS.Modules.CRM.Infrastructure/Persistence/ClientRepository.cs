// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Application.Errors;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.CRM.Infrastructure.Persistence;

public sealed class ClientRepository : IClientRepository
{
    private readonly CrmDbContext _db;

    public ClientRepository(CrmDbContext db) => _db = db;

    public Task<Client?> FindAsync(ClientId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.Clients.FirstOrDefaultAsync(c => c.Id == id && c.TenantId == tenantId, cancellationToken);

    public Task<Client?> FindByLinkedActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.Clients.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.LinkedActorId == actorId, cancellationToken);

    // #2659 — cross-tenant on purpose, and the ONE query in CRM that is. It answers "which studios is this
    // person a client of", which is a question about a PERSON, not about a studio — and the asker is that
    // person, about themselves.
    public async Task<IReadOnlyList<Client>> GetByLinkedActorAcrossTenantsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.Clients
            .Where(c => c.LinkedActorId == actorId && !c.IsErased)
            .OrderBy(c => c.TenantId).ThenBy(c => c.Id) // #11449 — a stable order for the spaces of one person (the screens re-sort by the name they show)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Client>> GetByGuardianAcrossTenantsAsync(PlatformActorId guardian, CancellationToken cancellationToken)
        => await _db.Clients
            .Where(c => c.GuardianActorId == guardian && !c.IsErased)
            .OrderBy(c => c.TenantId).ThenBy(c => c.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<Client?> FindByEmailAsync(TenantId tenantId, string email, CancellationToken cancellationToken)
        => _db.Clients.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Email == email, cancellationToken);

    // #5119 — matches every STORED FORM that denotes this number, not the one string the caller happened
    // to hold. `Client.Phone` is a contact value, so the same phone lives in the table as `0671234567`,
    // `380671234567` or `+380671234567` depending on when and how it was written, and an exact-match
    // query silently returned zero for a person who is plainly there. Translates to `phone IN (…)`.
    public async Task<IReadOnlyList<Client>> FindByPhoneAsync(TenantId tenantId, string rawPhone, CancellationToken cancellationToken)
    {
        var forms = PhoneMatchForms.For(rawPhone);
        if (forms.Count == 0)
            return [];

        return await _db.Clients
            .Where(c => c.TenantId == tenantId && !c.IsErased && c.Phone != null && forms.Contains(c.Phone))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Client>> FindByConfirmedPhoneAsync(TenantId tenantId, string rawPhone, CancellationToken cancellationToken)
    {
        var forms = PhoneMatchForms.For(rawPhone);
        if (forms.Count == 0)
            return [];

        return await _db.Clients
            .Where(c => c.TenantId == tenantId && !c.IsErased && !c.IsPhoneUnconfirmed && c.Phone != null && forms.Contains(c.Phone))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    // #2540 — the axis the roster never had. `RelationshipStartedAt` (#2542) is what makes this query
    // possible at all: before it, a client carried no time of any kind, so there was nothing to window by
    // and nothing to lay a feed on. Newest relationships first — the studio's question is "who joined".
    public async Task<IReadOnlyList<Client>> GetJoinedInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.Clients
            .Where(c => c.TenantId == tenantId && c.RelationshipStartedAt >= from && c.RelationshipStartedAt <= to)
            .OrderByDescending(c => c.RelationshipStartedAt)
            .ThenBy(c => c.Id) // #11449 — an import stamps one instant on many clients; the id keeps their order between reads
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Client>> SearchAsync(TenantId tenantId, string? searchTerm, int skip, int take, CancellationToken cancellationToken)
    {
        var query = _db.Clients.Where(c => c.TenantId == tenantId);
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim().ToLowerInvariant();
            query = query.Where(c =>
                c.FirstName.ToLower().Contains(term) ||
                c.LastName.ToLower().Contains(term) ||
                (c.Email != null && c.Email.Contains(term)));
        }

        // Id breaks ties: callers page this list, and without a unique last key two clients with the same name
        // can swap places between pages — one shown twice, one never.
        return await query.OrderBy(c => c.LastName).ThenBy(c => c.FirstName).ThenBy(c => c.Id)
            .Skip(skip).Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Client>> GetByIdsAsync(
        TenantId tenantId, IReadOnlyCollection<ClientId> ids, CancellationToken cancellationToken)
    {
        // An empty set is a legitimate caller state (a feed window with no rows in it), and translating
        // `WHERE Id IN ()` is not — short-circuit rather than round-trip.
        if (ids.Count == 0) return [];

        return await _db.Clients
            .Where(c => c.TenantId == tenantId && ids.Contains(c.Id))
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountAsync(TenantId tenantId, string? searchTerm, CancellationToken cancellationToken)
    {
        var query = _db.Clients.Where(c => c.TenantId == tenantId);
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim().ToLowerInvariant();
            query = query.Where(c =>
                c.FirstName.ToLower().Contains(term) ||
                c.LastName.ToLower().Contains(term) ||
                (c.Email != null && c.Email.Contains(term)));
        }

        return query.CountAsync(cancellationToken);
    }

    public Task<int> CountActiveAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.Clients.CountAsync(c => c.TenantId == tenantId && c.Status == ClientStatus.Active && !c.IsErased, cancellationToken);

    public Task AddAsync(Client client, CancellationToken cancellationToken)
    {
        _db.Clients.Add(client);
        return Task.CompletedTask;
    }

    // #8597 — the email key is enforced by the database only (uq_clients_tenant_email), so a second client with the same
    // email in a tenant used to reach the caller as a raw DbUpdateException carrying a constraint name. Knowing what a 23505
    // on THIS index means belongs here; the layers above see the documented key like any other refusal. Only this index is
    // translated: uq_clients_tenant_linked_actor (one client per platform actor) is a different invariant with different
    // advice for a person, so it stays untranslated until it has a key of its own.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: EmailIndexName })
        {
            throw new InvalidOperationException(DomainErrorCodes.Crm.ClientDuplicate, ex);
        }
    }

    internal const string EmailIndexName = "uq_clients_tenant_email";
}
