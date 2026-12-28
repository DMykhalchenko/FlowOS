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
        var cutoff = _timeProvider.GetUtcNow() - Order.PaymentWindow;
        var left = 0;   // rows that stay waiting: the next page starts past them, so they never crowd out newer ones
        IReadOnlyList<Order> due;
        do
        {
            await using (var scope = _scopeFactory.CreateAsyncScope())
            {
                due = await scope.ServiceProvider.GetRequiredService<IOrderRepository>()
                    .GetPendingPlacedBeforeAsync(cutoff, left, BatchSize, cancellationToken).ConfigureAwait(false);
            }

            foreach (var order in due)
            {
                if (!await LapseAsync(order, cancellationToken).ConfigureAwait(false))
                    left++;
            }
        }
        while (due.Count == BatchSize);
    }

    // False when the order is still waiting afterwards.
    private async Task<bool> LapseAsync(Order order, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            if (await ShopOrderPaidConfirmation.ConfirmIfPaidAsync(scope.ServiceProvider, order.TenantId, order.Id.Value, cancellationToken).ConfigureAwait(false))
                return true;

            // Part of the price is in: the order is not an unpaid one, and whether to give it up is the space's move.
            if (await ShopOrderPaidConfirmation.HoldsMoneyAsync(scope.ServiceProvider, order.TenantId, order.Id.Value, cancellationToken).ConfigureAwait(false))
                return false;

            await scope.ServiceProvider.GetRequiredService<CancelOrderHandler>()
                .HandleAsync(new CancelOrderCommand(order.TenantId, order.Id), cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException ex)
        {
            // Cancelled or handed over while the sweep ran: the next tick reads it again.
            _logger.LogInformation("ShopOrderPaymentLapse: order {OrderId} left as it is ({Code}).", order.Id.Value, ex.Message);
            return false;
        }
    }
}
