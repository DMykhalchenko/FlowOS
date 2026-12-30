// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

// #6293 — the Teacher facet's own money: payments/debts/credits this PRACTITIONER is owed, not the
// studio. Owner ruling on #6273 Q5: «Оплати» is facet-oriented, so this is a second client beside
// IHostPaymentClient rather than a widened one — the query key (a payee, not a tenant) and its
// cross-tenant shape are different enough that one interface pretending to cover both would need a
// nullable tenant parameter threaded through every method, exactly the shape ADR-0019 replaced.
//
// Scoped to HOTELING (owner ruling, 2026-09-26, recorded on the issue): DEC-107 keeps Payments
// tenant-required, so a fully venue-less booking never provisions an Order at all — every row this
// client can ever surface still carries a real Order.TenantId (the studio), only Order.Payee differs
// from it. Reopening DEC-107 to cover the fully-venue-less case is its own, larger design question.
//
// Deliberately READ-ONLY: no Accept/Refund/RecordOffline/RecordComp. Two reasons, not one — see the
// domain review on #6293. First, the actor-scoped rule now exists (INV-PAY-040, #9066: the acting party
// of Accept/Refund/RecordOffline must be the order's Payee, so the venue's admin is refused), but this
// client does not yet pass the practitioner as the acting party — wiring it is UI work. Second, and independently: FeedPage's own ambient TenantId is
// per-PAGE, one value for the whole session, while a payee-scoped list's rows each carry their OWN,
// possibly-different TenantId (one row per studio hotelled at) — the existing PaymentDetail/DebtDetail/
// CreditDetail sheets take a single TenantId parameter and have nothing to plug a per-row one into.
// Both gaps are follow-up work if product wants the actions; this client ships the list only.
public interface ITeacherPaymentClient
{
    Task<IReadOnlyList<HostPaymentView>> GetInWindowAsync(Guid actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    Task<IReadOnlyList<HostDebtView>> GetOutstandingInWindowAsync(Guid actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    Task<IReadOnlyList<HostCreditView>> GetOverSettledAsync(Guid actorId, CancellationToken cancellationToken);
}

// Same per-operation fresh-scope discipline as HostPaymentClient (ADR-0014, #3453): a Web-layer
// I*Client must not constructor-inject a repository or handler directly.
public sealed class TeacherPaymentClient : ITeacherPaymentClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public TeacherPaymentClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<IReadOnlyList<HostPaymentView>> GetInWindowAsync(
        Guid actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPayeePaymentsInWindowQueryHandler>();
        var dtos = await handler.HandleAsync(
            new GetPayeePaymentsInWindowQuery(Payee(actorId), from, to), cancellationToken).ConfigureAwait(false);

        // #6743 — each row's owning studio: this read spans every studio the teacher hotels at, so the row has to say
        // whose payment it is.
        var studioNames = await ResolveStudioNamesAsync(scope, dtos.Select(d => d.TenantId), cancellationToken).ConfigureAwait(false);

        return dtos.Select(d => ToView(d) with { StudioName = StudioOf(studioNames, d.TenantId) }).ToList();
    }

    public async Task<IReadOnlyList<HostDebtView>> GetOutstandingInWindowAsync(
        Guid actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetOutstandingOrdersByPayeeInWindowQueryHandler>();
        var dtos = await handler.HandleAsync(
            new GetOutstandingOrdersByPayeeInWindowQuery(Payee(actorId), from, to), cancellationToken).ConfigureAwait(false);

        // Unlike HostPaymentClient.GetOutstandingInWindowAsync, no CRM-name backfill here: that path
        // resolves against ONE tenant, and a payee-scoped result spans as many tenants as studios
        // hotelled at — resolving each row's own studio's CRM client is real added work for a
        // display-name nicety, not attempted in this slice. A row with no ClientDisplayName already
        // set falls back to nothing shown, the same degradation an unresolvable client gets elsewhere.
        var studioNames = await ResolveStudioNamesAsync(scope, dtos.Select(d => d.TenantId), cancellationToken).ConfigureAwait(false);

        return dtos.Select(d => new HostDebtView(
            d.OrderId, d.SubjectRef, d.ClientId, d.Description,
            d.AmountDueKopecks, d.SettledKopecks, d.OutstandingKopecks, d.CreatedAt, d.ClientDisplayName,
            d.HasSettlementInFlight, StudioOf(studioNames, d.TenantId), Remindable: d.Remindable)).ToList();
    }

    public async Task<IReadOnlyList<HostCreditView>> GetOverSettledAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetOverSettledOrdersByPayeeQueryHandler>();
        var dtos = await handler.HandleAsync(
            new GetOverSettledOrdersByPayeeQuery(Payee(actorId)), cancellationToken).ConfigureAwait(false);

        var studioNames = await ResolveStudioNamesAsync(scope, dtos.Select(d => d.TenantId), cancellationToken).ConfigureAwait(false);

        return dtos.Select(d => new HostCreditView(
            d.OrderId, d.SubjectRef, d.ClientId, d.Description,
            d.AmountDueKopecks, d.SettledKopecks, d.OutstandingKopecks, d.CreatedAt, d.ClientDisplayName,
            StudioOf(studioNames, d.TenantId))).ToList();
    }

    // One lookup per DISTINCT tenant (RentChargeClient's pattern), shared by payments, debts and credits (#6748). A tenant
    // that cannot be named maps to null — never a GUID.
    private static async Task<Dictionary<Guid, string?>> ResolveStudioNamesAsync(
        AsyncServiceScope scope, IEnumerable<Guid?> tenantIds, CancellationToken cancellationToken)
    {
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var names = new Dictionary<Guid, string?>();
        foreach (var tenantId in tenantIds.Where(t => t is not null).Select(t => t!.Value).Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            names[tenantId] = string.IsNullOrWhiteSpace(tenant?.Name) ? null : tenant.Name;
        }

        return names;
    }

    private static string? StudioOf(Dictionary<Guid, string?> names, Guid? tenantId)
        => tenantId is { } t ? names.GetValueOrDefault(t) : null;

    private static ConnectionOwner Payee(Guid actorId) => ConnectionOwner.Practitioner(new PlatformActorId(actorId));

    // Same shape as HostPaymentClient.ToView — ClientId stays Guid.Empty for the same reason
    // (#5698: Payment/Debt/Credit rows are deliberately face-less in the feed).
    private static HostPaymentView ToView(PaymentDto dto) => new(
        dto.Id, dto.OrderId, dto.AmountKopecks, dto.Description, dto.Status,
        dto.ClientDisplayName, dto.CreatedAt, dto.AcceptedAt, dto.AcceptedMethod,
        dto.RefundedAt, dto.RefundReason, dto.RefundOwedAt, dto.Kind, dto.CompletedAt, Provider: dto.Provider, ReturnedKopecks: dto.ReturnedKopecks, TenantId: dto.TenantId, RefundDueKopecks: dto.RefundDueKopecks, PayerId: dto.ClientId);
}
