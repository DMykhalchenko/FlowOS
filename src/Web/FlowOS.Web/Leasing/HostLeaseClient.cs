// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

// #4646 — the Web-layer reach into DEC-098's consent lifecycle. Leasing itself learns no display name
// and no hall name: HallId travels through the aggregate as an opaque Guid (never Scheduling's HallId)
// and the grantee is a bare PlatformActorId, so both are resolved HERE, in the composition root, the
// same way RentChargeClient resolves a payer's name (#4642).
public interface IHostLeaseClient
{
    // The GRANTING studio's own leases — tenant-scoped, so this is the landlord's whole view.
    // Unwindowed on purpose: a venue holds a handful of leases, not the unbounded span a client
    // roster has, and the repository carries no window of its own.
    Task<IReadOnlyList<HostLeaseDto>> GetForStudioAsync(TenantId studioTenantId, CancellationToken cancellationToken);

    // The GRANTEE's own view, across every venue that has offered them space — keyed on the actor and
    // deliberately NOT on a tenant (a teacher leasing from three studios is the normal case).
    Task<IReadOnlyList<HostLeaseDto>> GetForGranteeAsync(PlatformActorId granteeActorId, CancellationToken cancellationToken);

    // Whom a studio can offer a hall to. The DOMAIN accepts any actor (HostLease.Propose requires no
    // collaboration — #4626 was explicit that the two correlate without a foreign key); this narrowing
    // to the studio's own collaborators is the FORM's, because a picker over every actor on the
    // platform is not a picker.
    Task<IReadOnlyList<LeaseCandidate>> GetLeaseCandidatesAsync(TenantId studioTenantId, CancellationToken cancellationToken);

    Task<HostLeaseId> ProposeAsync(
        TenantId studioTenantId,
        PlatformActorId granteeActorId,
        Guid? hallId,
        DateTimeOffset effectiveFromUtc,
        DateTimeOffset effectiveToUtc,
        long rateKopecks,
        CancellationToken cancellationToken);

    // Accept/Decline carry the ACTING actor, and the handler refuses a lease offered to anyone else
    // (DEC-032/DEC-098). The row is tenant-owned by the studio, so tenant scope alone cannot express
    // "the other party agreed" — passing the actor through is the enforcement, not a formality.
    // Both return the row READ BACK after the transition, carrying the STUDIO's name — the grantee's
    // surface renders whose venue it is, and that is the name it already had on screen.
    Task<HostLeaseDto> AcceptAsync(TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken);

    Task<HostLeaseDto> DeclineAsync(TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken);

    // Withdraw/End are the STUDIO's, and tenant scope IS the whole authorisation there. Both return the
    // row READ BACK after the transition (the RentChargeClient precedent), so the caller renders what the
    // store holds rather than the outcome it expected.
    Task<HostLeaseDto> WithdrawAsync(TenantId studioTenantId, HostLeaseId id, CancellationToken cancellationToken);

    Task<HostLeaseDto> EndAsync(TenantId studioTenantId, HostLeaseId id, string reasonCode, CancellationToken cancellationToken);

    // #6328 — the classes the grant was used for. A paid lease: the classes its rent charges were raised for,
    // each with that charge. A free lease raises none (DEC-096), so its classes are read off the slot's own
    // owner, tenant, hall and start (GetLeasedSlotsInWindowQuery) and carry no charge.
    Task<IReadOnlyList<LeaseClassDto>> GetClassesAsync(HostLeaseDto lease, CancellationToken cancellationToken);
}

// Each operation resolves its handlers/repository from a fresh DI child scope rather than
// constructor-injecting them, so an overlapping call from the feed and its detail sheet never race on
// the one circuit-scoped DbContext (ADR-0014, the #2453 hazard).
public sealed class HostLeaseClient : IHostLeaseClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    private readonly StudioTime _studioTime;

    public HostLeaseClient(IServiceScopeFactory scopeFactory, StudioTime studioTime)
    {
        _scopeFactory = scopeFactory;
        _studioTime = studioTime;
    }

    public async Task<IReadOnlyList<HostLeaseDto>> GetForStudioAsync(TenantId studioTenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var leases = scope.ServiceProvider.GetRequiredService<IHostLeaseRepository>();
        var rows = await leases.ListForStudioAsync(studioTenantId, cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0) return [];

        var halls = await ResolveHallNamesAsync(scope.ServiceProvider, studioTenantId, cancellationToken).ConfigureAwait(false);
        var grantees = await ResolveGranteesAsync(
            scope.ServiceProvider, rows.Select(r => r.GranteeActorId).Distinct(), cancellationToken).ConfigureAwait(false);
        var rentals = RentalPrices(await scope.ServiceProvider.GetRequiredService<IHallRentalRequestRepository>()
            .ListForLandlordAsync(studioTenantId, cancellationToken).ConfigureAwait(false));

        return rows
            .Select(r => ToLandlordDto(r, grantees, HallName(halls, r.HallId)) with { RentalPriceKopecks = PriceOf(rentals, r.Id.Value) })
            .ToList();
    }

    public async Task<IReadOnlyList<HostLeaseDto>> GetForGranteeAsync(PlatformActorId granteeActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var leases = scope.ServiceProvider.GetRequiredService<IHostLeaseRepository>();
        var rows = await leases.ListForGranteeAsync(granteeActorId, cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0) return [];

        // Studio names batch-resolved once per distinct tenant, mirroring
        // RentChargeClient.GetForPractitionerAsync / CollaborationClient (#1911).
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var studios = new Dictionary<Guid, Tenant?>();
        var hallsByTenant = new Dictionary<Guid, IReadOnlyDictionary<Guid, string>>();
        foreach (var tenantId in rows.Select(r => r.TenantId).Distinct())
        {
            studios[tenantId.Value] = await tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);

            // A hall belongs to the studio that owns it, so the lookup is per tenant — a grantee's rows
            // span venues, and one flat hall dictionary would resolve a hall id against the wrong studio.
            hallsByTenant[tenantId.Value] = await ResolveHallNamesAsync(scope.ServiceProvider, tenantId, cancellationToken)
                .ConfigureAwait(false);
        }

        var rentals = RentalPrices(await scope.ServiceProvider.GetRequiredService<IHallRentalRequestRepository>()
            .ListForRequesterAsync(granteeActorId, cancellationToken).ConfigureAwait(false));

        return rows
            .Select(r => ToGranteeDto(r, studios[r.TenantId.Value], HallName(hallsByTenant[r.TenantId.Value], r.HallId)) with { RentalPriceKopecks = PriceOf(rentals, r.Id.Value) })
            .ToList();
    }

    public async Task<IReadOnlyList<LeaseCandidate>> GetLeaseCandidatesAsync(TenantId studioTenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var collaborations = scope.ServiceProvider.GetRequiredService<IStudioCollaborationRepository>();

        // take: the page size the collaborations surface itself uses. A studio with more collaborators
        // than this has a picker problem (search), not a paging one, and inventing paging on a select
        // would be a surface nobody asked for.
        var rows = await collaborations.GetByTenantAsync(studioTenantId, skip: 0, take: 200, cancellationToken).ConfigureAwait(false);
        var active = rows.Where(c => c.Status == CollaborationStatus.Active).ToList();
        if (active.Count == 0) return [];

        var grantees = await ResolveGranteesAsync(
            scope.ServiceProvider, active.Select(c => c.PractitionerActorId).Distinct(), cancellationToken).ConfigureAwait(false);

        return active
            .Select(c => new LeaseCandidate(c.PractitionerActorId.Value, grantees.GetValueOrDefault(c.PractitionerActorId.Value).Name ?? string.Empty))
            .OrderBy(c => c.DisplayName, StringComparer.CurrentCulture)
            .ToList();
    }

    public async Task<HostLeaseId> ProposeAsync(
        TenantId studioTenantId,
        PlatformActorId granteeActorId,
        Guid? hallId,
        DateTimeOffset effectiveFromUtc,
        DateTimeOffset effectiveToUtc,
        long rateKopecks,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ProposeHostLeaseHandler>();
        var lease = await handler.HandleAsync(
            new ProposeHostLeaseCommand(studioTenantId, granteeActorId, hallId, effectiveFromUtc, effectiveToUtc, rateKopecks, _studioTime.Id),
            cancellationToken).ConfigureAwait(false);
        return lease.Id;
    }

    public async Task<HostLeaseDto> AcceptAsync(TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<AcceptHostLeaseHandler>();
        await handler.HandleAsync(new AcceptHostLeaseCommand(studioTenantId, id, granteeActorId), cancellationToken).ConfigureAwait(false);
        return await ReadBackForGranteeAsync(scope.ServiceProvider, studioTenantId, id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<HostLeaseDto> DeclineAsync(TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DeclineHostLeaseHandler>();
        await handler.HandleAsync(new DeclineHostLeaseCommand(studioTenantId, id, granteeActorId), cancellationToken).ConfigureAwait(false);
        return await ReadBackForGranteeAsync(scope.ServiceProvider, studioTenantId, id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<HostLeaseDto> WithdrawAsync(TenantId studioTenantId, HostLeaseId id, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<WithdrawHostLeaseHandler>();
        await handler.HandleAsync(new WithdrawHostLeaseCommand(studioTenantId, id), cancellationToken).ConfigureAwait(false);
        return await ReadBackAsync(scope.ServiceProvider, studioTenantId, id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<HostLeaseDto> EndAsync(TenantId studioTenantId, HostLeaseId id, string reasonCode, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<EndHostLeaseHandler>();
        await handler.HandleAsync(new EndHostLeaseCommand(studioTenantId, id, reasonCode), cancellationToken).ConfigureAwait(false);
        return await ReadBackAsync(scope.ServiceProvider, studioTenantId, id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LeaseClassDto>> GetClassesAsync(HostLeaseDto lease, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var landlord = new TenantId(lease.StudioTenantId);

        return lease.RateKopecks > 0
            ? await ChargedClassesAsync(scope.ServiceProvider, landlord, lease, cancellationToken).ConfigureAwait(false)
            : await FreeClassesAsync(scope.ServiceProvider, landlord, lease, cancellationToken).ConfigureAwait(false);
    }

    // A PAID lease: its rent charges are the authority. The rent handler resolves the authorising grant at the
    // class's CREATION instant, so a class created under this lease but starting after it ends is still this
    // lease's — and a class inside an overlapping renewal belongs to whichever grant charged it. A slot does not
    // store its creation instant, so no slot read can reproduce that; the charge already did. Cancelled charges
    // are left out with their cancelled classes — the use block's own exclusion, so the two always agree.
    private static async Task<IReadOnlyList<LeaseClassDto>> ChargedClassesAsync(
        IServiceProvider services, TenantId landlord, HostLeaseDto lease, CancellationToken cancellationToken)
    {
        var charges = await services.GetRequiredService<IRentChargeRepository>()
            .ListForLeaseAsync(landlord, HostLeaseId.From(lease.Id), cancellationToken)
            .ConfigureAwait(false);
        var bySlot = new Dictionary<Guid, RentCharge>();
        foreach (var charge in charges.Where(c => c.Status != RentChargeStatus.Cancelled))
        {
            if (OccurrenceRef.TryGetSlotId(charge.OccurrenceRef, out var slotId))
                bySlot[slotId] = charge;
        }

        if (bySlot.Count == 0) return [];

        var slots = await services.GetRequiredService<GetSlotsByIdsQueryHandler>()
            .HandleAsync(new GetSlotsByIdsQuery(landlord, bySlot.Keys), cancellationToken)
            .ConfigureAwait(false);

        return slots
            .OrderBy(s => s.StartUtc)
            .Select(s => new LeaseClassDto(s.Id, s.Title, s.StartUtc, bySlot[s.Id].AmountKopecks, bySlot[s.Id].Status.ToString()))
            .ToList();
    }

    // A FREE lease raises no charges (DEC-096), so nothing records which grant authorised a class: the slot's
    // own fields are all there is (GetLeasedSlotsInWindowQuery — owner, tenant, hall, start inside the window).
    // An approximation of the creation-instant rule, stated in the spec, not hidden here.
    private static async Task<IReadOnlyList<LeaseClassDto>> FreeClassesAsync(
        IServiceProvider services, TenantId landlord, HostLeaseDto lease, CancellationToken cancellationToken)
    {
        var slots = await services.GetRequiredService<GetLeasedSlotsInWindowQueryHandler>()
            .HandleAsync(
                new GetLeasedSlotsInWindowQuery(
                    landlord, new PlatformActorId(lease.GranteeActorId), lease.HallId, lease.EffectiveFromUtc, lease.EffectiveToUtc),
                cancellationToken)
            .ConfigureAwait(false);

        return slots
            .Select(s => new LeaseClassDto(s.Id, s.Title, s.StartUtc, ChargeKopecks: null, ChargeStatus: null))
            .ToList();
    }

    // The landlord's side, so the grantee's name and the hall's are resolved the same way the list does —
    // the caller re-renders this row in place and must not lose the two names it was already showing.
    private static async Task<HostLeaseDto> ReadBackAsync(
        IServiceProvider services, TenantId studioTenantId, HostLeaseId id, CancellationToken cancellationToken)
    {
        var leases = services.GetRequiredService<IHostLeaseRepository>();
        var lease = await leases.FindAsync(studioTenantId, id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("host_lease.not_found");

        var halls = await ResolveHallNamesAsync(services, studioTenantId, cancellationToken).ConfigureAwait(false);
        var grantees = await ResolveGranteesAsync(services, [lease.GranteeActorId], cancellationToken).ConfigureAwait(false);

        // #11645 — the row the caller re-renders in place keeps the price of its rental: without it «Завершити» turned «525 ₴» back into «безкоштовно».
        var rentals = RentalPrices(await services.GetRequiredService<IHallRentalRequestRepository>().ListForLandlordAsync(studioTenantId, cancellationToken).ConfigureAwait(false));

        return ToLandlordDto(lease, grantees, HallName(halls, lease.HallId)) with { RentalPriceKopecks = PriceOf(rentals, lease.Id.Value) };
    }

    // The grantee's side of the same read-back: the studio's name and the hall's, never the grantee's
    // own (they know it), matching which half of the DTO GetForGranteeAsync populates.
    private static async Task<HostLeaseDto> ReadBackForGranteeAsync(
        IServiceProvider services, TenantId studioTenantId, HostLeaseId id, CancellationToken cancellationToken)
    {
        var leases = services.GetRequiredService<IHostLeaseRepository>();
        var lease = await leases.FindAsync(studioTenantId, id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("host_lease.not_found");

        var tenants = services.GetRequiredService<ITenantRepository>();
        var tenant = await tenants.FindAsync(studioTenantId, cancellationToken).ConfigureAwait(false);
        var halls = await ResolveHallNamesAsync(services, studioTenantId, cancellationToken).ConfigureAwait(false);

        var rentals = RentalPrices(await services.GetRequiredService<IHallRentalRequestRepository>().ListForRequesterAsync(lease.GranteeActorId, cancellationToken).ConfigureAwait(false));

        return ToGranteeDto(lease, tenant, HallName(halls, lease.HallId)) with { RentalPriceKopecks = PriceOf(rentals, lease.Id.Value) };
    }

    private static async Task<IReadOnlyDictionary<Guid, string>> ResolveHallNamesAsync(
        IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        var halls = services.GetRequiredService<GetHallsHandler>();
        var rows = await halls.HandleAsync(new GetHallsQuery(tenantId), cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(h => h.Id, h => h.Name);
    }

    // A grantee's name and — #6328 — the slug of their public page, the two values the landlord's sheet renders
    // and nothing more: a studio resolving a THIRD PARTY's identity has no business reading that person's bio,
    // gallery or location (#4642), so only public fields leave this method. The slug is gated as `/p/{Slug}`
    // itself gates it (GetPublicProfileBySlugQuery: Active only, the EventDetailClient #4801 precedent), so the
    // sheet never links to a page that would refuse its reader.
    private static async Task<Dictionary<Guid, (string? Name, string? Slug)>> ResolveGranteesAsync(
        IServiceProvider services, IEnumerable<PlatformActorId> actorIds, CancellationToken cancellationToken)
    {
        var profiles = services.GetRequiredService<IPractitionerProfileRepository>();
        var resolved = new Dictionary<Guid, (string? Name, string? Slug)>();
        foreach (var actorId in actorIds)
        {
            var profile = await profiles.FindByActorAsync(actorId, cancellationToken).ConfigureAwait(false);
            resolved[actorId.Value] = (
                profile?.DisplayName,
                profile is { IsLinkable: true } ? profile.Slug.Value : null);
        }

        return resolved;
    }

    // Same gate `/s/{Slug}` applies (EventDetailClient, #4801): an Active tenant with a slug, or no link.
    private static string? StudioSlug(Tenant? tenant) =>
        tenant is { Status: TenantStatus.Active } && !string.IsNullOrEmpty(tenant.Slug) ? tenant.Slug : null;

    // Null HallId is the domain's own "every hall the studio holds" (HostLease.AuthorisesAt), so it
    // stays null here and the SURFACE names it — «вся студія» is a localized word, and this layer must
    // not bake one language into a DTO. A hall id that resolves to nothing (deleted since the lease was
    // proposed) is also null: the lease still authorises what it authorised, and the alternative is
    // printing a GUID at a person.
    private static string? HallName(IReadOnlyDictionary<Guid, string> halls, Guid? hallId) =>
        hallId is { } id && halls.TryGetValue(id, out var name) ? name : null;

    // The landlord's half: the grantee's name and page, never the studio's own.
    private static HostLeaseDto ToLandlordDto(
        HostLease lease, IReadOnlyDictionary<Guid, (string? Name, string? Slug)> grantees, string? hallName)
    {
        var grantee = grantees.GetValueOrDefault(lease.GranteeActorId.Value);
        return ToDto(lease, studioName: string.Empty, grantee.Name, hallName) with { GranteeProfileSlug = grantee.Slug };
    }

    // The grantee's half: the studio's name and page, never the grantee's own.
    // #11645 — a lease born of a confirmed hall rental carries a zero rate by design (the window is billed once, as a charge, D18-C1), so its price is on the request that made it. Read from the requests the caller
    // already lists, keyed by the lease they created; a lease from a real proposal has no entry and reads its own rate.
    private static IReadOnlyDictionary<Guid, long> RentalPrices(IReadOnlyList<FlowOS.Modules.Leasing.Domain.Rentals.HallRentalRequest> requests) =>
        requests
            .Where(r => r.HostLeaseId is not null && r.PriceKopecks is not null)
            .GroupBy(r => r.HostLeaseId!.Value.Value)
            .ToDictionary(g => g.Key, g => g.First().PriceKopecks!.Value);

    // Null for a lease no rental made — NOT zero, which would read as a free one.
    private static long? PriceOf(IReadOnlyDictionary<Guid, long> rentals, Guid leaseId) => rentals.TryGetValue(leaseId, out var price) ? price : null;

    private static HostLeaseDto ToGranteeDto(HostLease lease, Tenant? studio, string? hallName) =>
        ToDto(lease, studio?.Name, granteeName: string.Empty, hallName) with { StudioSlug = StudioSlug(studio) };

    private static HostLeaseDto ToDto(HostLease lease, string? studioName, string? granteeName, string? hallName) => new(
        lease.Id.Value,
        lease.TenantId.Value,
        studioName ?? string.Empty,
        lease.GranteeActorId.Value,
        granteeName ?? string.Empty,
        lease.HallId,
        hallName,
        lease.EffectiveFromUtc,
        lease.EffectiveToUtc,
        lease.RateKopecks,
        lease.Status.ToString(),
        lease.ProposedAt,
        lease.AcceptedAt,
        lease.TerminatedAt,
        lease.EndReasonCode);
}

// The Web-layer read shape of a HostLease. StudioName/GranteeDisplayName are populated by whichever
// side asked (the studio already knows its own name; the grantee already knows theirs) — never both,
// so a caller does not read a name nobody resolved as if it were real. Same rule RentChargeDto states.
public sealed record HostLeaseDto(
    Guid Id,
    Guid StudioTenantId,
    string StudioName,
    Guid GranteeActorId,
    string GranteeDisplayName,
    Guid? HallId,
    string? HallName,
    DateTimeOffset EffectiveFromUtc,
    DateTimeOffset EffectiveToUtc,
    long RateKopecks,
    string Status,
    DateTimeOffset ProposedAt,
    DateTimeOffset? AcceptedAt,
    DateTimeOffset? TerminatedAt,
    string? EndReasonCode,
    // #6328 — the counterparty's public page, populated by the same side that populates its name and null
    // whenever that page would refuse the reader (an inactive profile or studio): the sheet renders a link
    // only when one of these is set.
    string? GranteeProfileSlug = null,
    string? StudioSlug = null,
    // #11645 — the price taken when the rental that made this lease was confirmed; null for a lease that came from a proposal, whose own RateKopecks is the term.
    long? RentalPriceKopecks = null)
{
    // #5571 — mirrors `HostLease.AuthorisesAt` (Leasing domain, `HostLease.cs`) EXACTLY, boundary
    // included (`nowUtc < EffectiveToUtc`, not `<=` — expiry is a read, never a stored transition,
    // DEC-098). A caller predicting ownership off this DTO — a UI note, never a create decision, which
    // stays `HostLeaseOwnership.ResolveAsync`'s alone to make — must agree with the domain at the one
    // instant that is easiest to get backwards: the lease's own last live second.
    public bool AuthorisesAt(DateTimeOffset nowUtc, Guid? hallId) =>
        Status == "Active"
        && nowUtc >= EffectiveFromUtc
        && nowUtc < EffectiveToUtc
        && (HallId is null || HallId == hallId);
}

public sealed record LeaseCandidate(Guid ActorId, string DisplayName);
