// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Queries;

public interface IClientRepository
{
    Task<Client?> FindAsync(ClientId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<Client?> FindByLinkedActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken);

    // #2659 — every studio this person is a client OF. A student holds no tenant claim (they belong to no
    // studio; they are a CLIENT of one or more), and notifications are tenant-scoped — so the studios have to
    // come from their client rows, not from a claim they do not have. Without this the notification settings
    // page is empty for exactly the people who can actually receive notifications.
    Task<IReadOnlyList<Client>> GetByLinkedActorAcrossTenantsAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // #13852 — the cards this person added as their children, in every space; an erased one is left out.
    Task<IReadOnlyList<Client>> GetByGuardianAcrossTenantsAsync(PlatformActorId guardian, CancellationToken cancellationToken);
    Task<Client?> FindByEmailAsync(TenantId tenantId, string email, CancellationToken cancellationToken);

    // #4513 — every non-erased client of this tenant whose normalized Phone matches, so the caller can
    // tell an unambiguous hit from zero or several. An erased client's Phone is already wiped (see
    // Client.Erase), so this excludes them without a separate filter, but IsErased is checked explicitly
    // anyway — an intent this method's caller should not have to derive from a side effect elsewhere.
    // #5119 — takes the number as the CALLER has it and matches every stored form that denotes it
    // (`PhoneMatchForms`). It used to take an already-normalized string and compare it exactly, which
    // made the answer depend on which of several equivalent shapes both sides happened to carry.
    Task<IReadOnlyList<Client>> FindByPhoneAsync(TenantId tenantId, string rawPhone, CancellationToken cancellationToken);

    /// <summary>
    /// DEC-282 item 5 / DEC-133 — the same lookup, over the clients whose phone something PROVED (a code, an account, the host's
    /// own hand). A client created through «без облікового запису» (<see cref="Client.IsPhoneUnconfirmed"/>) is never found by it,
    /// so a verified phone can never attach to — or merge with — a number somebody merely typed. The dedup key of every door
    /// that has proof in hand; <see cref="FindByPhoneAsync"/> stays the host's own view, which sees every record. The
    /// repository filters in the query; this default filters what <see cref="FindByPhoneAsync"/> returned, so a test double
    /// keeps the rule.
    /// </summary>
    async Task<IReadOnlyList<Client>> FindByConfirmedPhoneAsync(TenantId tenantId, string rawPhone, CancellationToken cancellationToken)
        => [.. (await FindByPhoneAsync(tenantId, rawPhone, cancellationToken).ConfigureAwait(false)).Where(c => !c.IsPhoneUnconfirmed)];

    Task<IReadOnlyList<Client>> SearchAsync(TenantId tenantId, string? searchTerm, int skip, int take, CancellationToken cancellationToken);

    // Resolve a known SET of clients in one round-trip (#2506). A caller holding N client ids — a feed
    // cell projecting another module's rows, which carry a ClientId but never a name — would otherwise
    // issue N FindAsync calls, i.e. N queries on a circuit-scoped DbContext.
    Task<IReadOnlyList<Client>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ClientId> ids, CancellationToken cancellationToken);
    // The read behind the «Клієнти» feed cell (#2540, epic #2473) — every client whose relationship with
    // this studio BEGAN inside [from, to]. The retired screen showed nothing until you typed a search: you
    // had to already know who you were looking for to ask who your clients are. The window is what makes
    // the cell honest at the scale page-canon §6 names itself ("thousands of CRM clients") — it does not
    // ask for all of them, it asks for the ones who joined in the span you are looking at.
    Task<IReadOnlyList<Client>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<int> CountAsync(TenantId tenantId, string? searchTerm, CancellationToken cancellationToken);

    // #7554 — the clients of the space with status Active who are not erased: the number on the operator's studio card. Default member so the many test fakes stay unchanged; the real repository answers.
    Task<int> CountActiveAsync(TenantId tenantId, CancellationToken cancellationToken)
        => throw new NotSupportedException("CountActiveAsync must be implemented by the real repository.");
    Task AddAsync(Client client, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
