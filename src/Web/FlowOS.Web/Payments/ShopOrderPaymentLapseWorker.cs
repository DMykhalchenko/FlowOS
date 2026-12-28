// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.Aggregates;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Payments;

// #9392 (DEC-445) — a shop order nobody paid lapses after three days: it is cancelled and its stock goes back. The debt is voided by the consumer of
// OrderCancelled. An order Payments already holds as paid is confirmed instead, and a partly paid one is left alone. One scope per row: a lost race on one order leaves the others alone.
internal sealed class ShopOrderPaymentLapseWorker : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);
    private const int BatchSize = 200;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ShopOrderPaymentLapseWorker> _logger;

    public ShopOrderPaymentLapseWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<ShopOrderPaymentLapseWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override Task ExecuteTickAsync(CancellationToken cancellationToken) => SweepAsync(cancellationToken);

    internal async Task SweepAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Order> due;
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            due = await scope.ServiceProvider.GetRequiredService<IOrderRepository>()
                .GetPendingPlacedBeforeAsync(_timeProvider.GetUtcNow() - Order.PaymentWindow, BatchSize, cancellationToken).ConfigureAwait(false);
        }

        foreach (var order in due)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                if (await ShopOrderPaidConfirmation.ConfirmIfPaidAsync(scope.ServiceProvider, order.TenantId, order.Id.Value, cancellationToken).ConfigureAwait(false))
                    continue;

                // Part of the price is in: the order is not an unpaid one, and whether to give it up is the space's move.
                if (await ShopOrderPaidConfirmation.HoldsMoneyAsync(scope.ServiceProvider, order.TenantId, order.Id.Value, cancellationToken).ConfigureAwait(false))
                    continue;

                await scope.ServiceProvider.GetRequiredService<CancelOrderHandler>()
                    .HandleAsync(new CancelOrderCommand(order.TenantId, order.Id), cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                // Cancelled or handed over while the sweep ran: the next tick reads it again.
                _logger.LogInformation("ShopOrderPaymentLapse: order {OrderId} left as it is ({Code}).", order.Id.Value, ex.Message);
            }
        }
    }
}
