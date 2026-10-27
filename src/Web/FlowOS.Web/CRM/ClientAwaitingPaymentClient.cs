// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.CRM;

public interface IClientAwaitingPaymentClient
{
    // #8286 — keyed by the CRM client id. A client who owes nothing is ABSENT from the result.
    Task<IReadOnlyDictionary<Guid, ClientAwaitingPayment>> GetAsync(
        TenantId tenantId, IReadOnlyCollection<ClientDto> clients, CancellationToken cancellationToken);
}

// SCOPE-ISOLATED (ADR-0014), like ClientVisitsClient.
//
// «Unpaid booking» is the system's own definition: the OPEN «оплата очікується» items the studio holds (D14-H8, #7329), one per booking
// whose order still owes. They are few (an item closes the moment the order is settled or voided), so this reads each one's order
// instead of scanning every order of the tenant and its payments — paid-state is derived from settlements (ADR-0017), which is why
// «owes» cannot be a WHERE clause over orders. The order is found by the booking's subject ref, the way PaymentAwaitingResolver closes the
// item, and its outstanding sum is the domain's own (Order.OutstandingKopecks), so a deposit that covers part of a class leaves the rest.
//
// WHO owes: an order is billed to a CRM client (a booking the host made) OR to the platform actor who booked it themselves (#4638 — two
// identity spaces, both written in production). The second is mapped to the person's row by the account the client is linked to
// (Client.LinkedActorId); an order whose payer is no client of this list has no row to hang the sum on and is left out, not guessed.
// Sequential by design — the scope shares one DbContext.
public sealed class ClientAwaitingPaymentClient : IClientAwaitingPaymentClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _time;

    public ClientAwaitingPaymentClient(IServiceScopeFactory scopeFactory, TimeProvider time)
    {
        _scopeFactory = scopeFactory;
        _time = time;
    }

    public async Task<IReadOnlyDictionary<Guid, ClientAwaitingPayment>> GetAsync(
        TenantId tenantId, IReadOnlyCollection<ClientDto> clients, CancellationToken cancellationToken)
    {
        var byActor = clients.Where(c => c.LinkedActorId.HasValue).GroupBy(c => c.LinkedActorId!.Value).ToDictionary(g => g.Key, g => g.First().Id);
        var known = clients.Select(c => c.Id).ToHashSet();

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var items = await sp.GetRequiredService<IActionItemRepository>()
            .GetOpenVisibleAsync([ActionItemRecipient.ForSpace(tenantId).Value], _time.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);

        var orders = sp.GetRequiredService<IOrderRepository>();
        var payments = sp.GetRequiredService<IPaymentRepository>();
        var owed = new Dictionary<Guid, ClientAwaitingPayment>();

        foreach (var item in items.Where(i => i is { Type: ActionItemType.PaymentAwaiting, SubjectKind: ActionItemSubjectKind.Booking }))
        {
            var order = await orders
                .FindBySubjectRefAsync(tenantId, BookingPaymentOrderId.For(item.SubjectId), cancellationToken).ConfigureAwait(false);
            if (order is null || PersonOf(order.ClientId, byActor, known) is not { } clientId)
                continue;

            var settlements = await payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
            var outstanding = order.OutstandingKopecks(settlements.Select(SettlementLine.From));
            if (outstanding <= 0)
                continue;

            owed[clientId] = owed.TryGetValue(clientId, out var so) ? new(so.Bookings + 1, so.Kopecks + outstanding) : new(1, outstanding);
        }

        return owed;
    }

    private static Guid? PersonOf(PaymentClientId payer, IReadOnlyDictionary<Guid, Guid> clientOfActor, IReadOnlySet<Guid> known) =>
        payer.AsCrmClientId is { } crm
            ? known.Contains(crm) ? crm : null
            : payer.AsPlatformActorId is { } actor && clientOfActor.TryGetValue(actor.Value, out var linked) ? linked : null;
}
