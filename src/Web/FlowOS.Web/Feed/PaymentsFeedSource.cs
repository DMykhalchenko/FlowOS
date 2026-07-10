using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;

namespace FlowOS.Web.Feed;

// «Оплати» (#2326): pending payments awaiting acceptance, tenant-scoped. GetPendingPaymentsForHost
// filters to PaymentStatus.Pending only, so this feed never carries an accepted/completed/refunded
// payment — Accept is the only next-move that ever applies to an item here (see FeedPage.razor's
// FeedRole.Payments branch; Refund needs a different, not-yet-built source over accepted payments).
internal sealed class PaymentsFeedSource
{
    private readonly IHostPaymentClient _payments;

    public PaymentsFeedSource(IHostPaymentClient payments) => _payments = payments;

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var pending = await _payments.GetPendingAsync(tenantId.Value, cancellationToken).ConfigureAwait(false);
        return pending.Select(p => (IEventFeedItem)new PaymentFeedItem(ToDto(p))).ToList();
    }

    // HostPaymentView (the Web-layer client's own view) deliberately doesn't carry ClientId — the only
    // PaymentDto field PaymentFeedItem never reads is ClientId (see its accessors: Id/Description/
    // CreatedAt/CompletedAt/FailedAt/Status/AmountKopecks only), so a placeholder Guid.Empty here is
    // inert, not a lossy conversion. FailedAt/FailureCode/CompletedAt also have no HostPaymentView
    // equivalent — GetPendingAsync only ever returns Pending payments, so these are always null in
    // practice for this source regardless.
    private static PaymentDto ToDto(HostPaymentView view) => new(
        view.PaymentId, view.OrderId, ClientId: Guid.Empty, view.AmountKopecks,
        view.Description, view.Status, view.CreatedAt,
        CompletedAt: null, FailedAt: null, FailureCode: null,
        view.ClientDisplayName, view.AcceptedAt, view.AcceptedMethod,
        view.RefundedAt, view.RefundReason);
}
