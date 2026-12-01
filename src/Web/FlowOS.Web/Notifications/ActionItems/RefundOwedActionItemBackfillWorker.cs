// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Notifications.ActionItems;

// #10901 — the studio's «refund owed» item is opened by an outbox event, and an event already delivered is never delivered again. A payment that
// reached RefundOwed through a path with no consumer for it (a Monobank / LiqPay success after a Failed payment, before #10901) therefore has
// no item and never gets one: prod 19.11, flowos-ops#2855, a customer paid and nobody at the studio was told. This sweep makes the item a property of
// the state, not of one event: every payment in RefundOwed has its item, whatever path put it there. Creating an item that exists changes
// nothing (CreateActionItemHandler), so the sweep is safe to repeat and safe next to the event handlers. #11704: the item of a payment whose order's payee is a practitioner is the practitioner's own.
internal sealed class RefundOwedActionItemBackfillWorker : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    private const int PageSize = 200;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RefundOwedActionItemBackfillWorker> _logger;

    public RefundOwedActionItemBackfillWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<RefundOwedActionItemBackfillWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var payments = scope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var orders = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        var create = scope.ServiceProvider.GetRequiredService<CreateActionItemHandler>();

        var seen = 0;
        var opened = 0;
        while (true)
        {
            var page = await payments.GetRefundOwedAsync(seen, PageSize, cancellationToken).ConfigureAwait(false);
            foreach (var payment in page)
            {
                seen++;
                var practitioner = await PractitionerMoney.PayeeOfOrderAsync(orders, payment.TenantId, payment.OrderId, cancellationToken).ConfigureAwait(false);
                var created = await create.HandleAsync(
                    new CreateActionItemCommand(
                        payment.TenantId,
                        PractitionerMoney.RecipientOf(payment.TenantId, practitioner),
                        ActionItemType.RefundOwed,
                        ActionItemSubjectKind.Payment,
                        payment.Id.Value,
                        VisibleFromUtc: payment.RefundOwedAt ?? _timeProvider.GetUtcNow(),
                        DeadlineUtc: null,
                        ClassStartsAtUtc: null,
                        Now: _timeProvider.GetUtcNow()),
                    cancellationToken).ConfigureAwait(false);

                if (created)
                {
                    opened++;
                    _logger.LogWarning(
                        "RefundOwedBackfill: opened the missing refund-owed item for payment {PaymentId} on tenant {TenantId}, owed since {RefundOwedAt} ({Reason}).",
                        payment.Id.Value, payment.TenantId.Value, payment.RefundOwedAt, payment.RefundReason);
                }
            }

            if (page.Count < PageSize)
                break;
        }

        _logger.LogInformation("RefundOwedBackfill: {Seen} payment(s) owed back, {Opened} missing item(s) opened this sweep.", seen, opened);
    }
}
