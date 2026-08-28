// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

// #4642 — DEC-096's whole of v1: recorded and VISIBLE to the two parties. Read-side names come from the
// Web composition root (Leasing itself never learns a display name — RentPayer stays an opaque subject
// VO, per the module's own discipline), same shape CollaborationClient already uses for TenantName.
public interface IRentChargeClient
{
    // The LANDLORD's receivables — one row per rented occurrence this studio is owed for.
    Task<IReadOnlyList<RentChargeDto>> GetForLandlordAsync(TenantId landlordTenantId, CancellationToken cancellationToken);

    // The PRACTITIONER's own obligations, across every venue they lease from (deliberately cross-tenant).
    Task<IReadOnlyList<RentChargeDto>> GetForPractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // Only the landlord may settle (DEC-096) — the caller supplies the tenant it believes owns the row,
    // and SettleRentChargeHandler's own tenant-scoped lookup is the real enforcement.
    Task<RentChargeDto> SettleAsync(TenantId landlordTenantId, RentChargeId id, CancellationToken cancellationToken);

    Task<RentChargeDto> WaiveAsync(TenantId landlordTenantId, RentChargeId id, string reasonCode, CancellationToken cancellationToken);
}

// Each operation resolves its handlers/repository from a fresh DI child scope rather than
// constructor-injecting them, so an overlapping call from the feed and its detail sheet never race on
// the one circuit-scoped DbContext (ADR-0014, the #2453 hazard).
public sealed class RentChargeClient : IRentChargeClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public RentChargeClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<RentChargeDto>> GetForLandlordAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var charges = scope.ServiceProvider.GetRequiredService<IRentChargeRepository>();
        var rows = await charges.ListForLandlordAsync(landlordTenantId, cancellationToken).ConfigureAwait(false);

        if (rows.Count == 0) return [];

        // Only a Practitioner payer needs a name resolved (a Studio payer's own tenant is never this
        // landlord — RentCharge.Record refuses that row, DEC-096 IsCoherentWith).
        var practitioners = scope.ServiceProvider.GetRequiredService<IPractitionerClient>();
        var names = new Dictionary<Guid, string>();
        foreach (var actorId in rows.Where(r => r.Payer.Kind == RentPayerKind.Practitioner).Select(r => r.Payer.Id).Distinct())
        {
            var profile = await practitioners.GetOwnProfileAsync(new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false);
            names[actorId] = profile?.DisplayName ?? string.Empty;
        }

        return rows.Select(r => ToDto(r, names.GetValueOrDefault(r.Payer.Id), landlordName: string.Empty)).ToList();
    }

    public async Task<IReadOnlyList<RentChargeDto>> GetForPractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var charges = scope.ServiceProvider.GetRequiredService<IRentChargeRepository>();
        var rows = await charges.ListForPayerAsync(RentPayer.Practitioner(actorId), cancellationToken).ConfigureAwait(false);

        if (rows.Count == 0) return [];

        // Batch-resolves each distinct landlord's name once, mirroring CollaborationClient.GetOwnCollaborationsAsync.
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var landlordNames = new Dictionary<Guid, string>();
        foreach (var tenantId in rows.Select(r => r.TenantId.Value).Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            landlordNames[tenantId] = tenant?.Name ?? string.Empty;
        }

        return rows.Select(r => ToDto(r, payerName: string.Empty, landlordNames.GetValueOrDefault(r.TenantId.Value))).ToList();
    }

    public async Task<RentChargeDto> SettleAsync(TenantId landlordTenantId, RentChargeId id, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SettleRentChargeHandler>();
        await handler.HandleAsync(new SettleRentChargeCommand(landlordTenantId, id), cancellationToken).ConfigureAwait(false);

        var charges = scope.ServiceProvider.GetRequiredService<IRentChargeRepository>();
        var charge = await charges.FindAsync(landlordTenantId, id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("rent_charge.not_found");
        return ToDto(charge, payerName: string.Empty, landlordName: string.Empty);
    }

    public async Task<RentChargeDto> WaiveAsync(TenantId landlordTenantId, RentChargeId id, string reasonCode, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<WaiveRentChargeHandler>();
        await handler.HandleAsync(new WaiveRentChargeCommand(landlordTenantId, id, reasonCode), cancellationToken).ConfigureAwait(false);

        var charges = scope.ServiceProvider.GetRequiredService<IRentChargeRepository>();
        var charge = await charges.FindAsync(landlordTenantId, id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("rent_charge.not_found");
        return ToDto(charge, payerName: string.Empty, landlordName: string.Empty);
    }

    private static RentChargeDto ToDto(RentCharge charge, string? payerName, string? landlordName) => new(
        charge.Id.Value,
        charge.TenantId.Value,
        landlordName ?? string.Empty,
        charge.Payer.Kind.ToString(),
        charge.Payer.Id,
        payerName ?? string.Empty,
        charge.OccurrenceRef,
        charge.AmountKopecks,
        charge.Status.ToString(),
        charge.RecordedAt,
        charge.SettledAt,
        charge.WaivedAt,
        charge.CancelledAt,
        charge.TerminalReasonCode);
}

// The Web-layer read/write shape of a RentCharge. PayerDisplayName/LandlordName are populated by
// whichever side asked (the landlord already knows its own name; the payer already knows theirs) —
// never both, so a caller does not read a name nobody resolved as if it were real.
public sealed record RentChargeDto(
    Guid Id,
    Guid LandlordTenantId,
    string LandlordName,
    string PayerKind,
    Guid PayerId,
    string PayerDisplayName,
    string OccurrenceRef,
    long AmountKopecks,
    string Status,
    DateTimeOffset RecordedAt,
    DateTimeOffset? SettledAt,
    DateTimeOffset? WaivedAt,
    DateTimeOffset? CancelledAt,
    string? TerminalReasonCode);
