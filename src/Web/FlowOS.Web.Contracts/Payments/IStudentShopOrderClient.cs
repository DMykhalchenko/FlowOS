// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Commands;

namespace FlowOS.Web.Payments;

// #9392 (board MyPaymentsOrder) — a shop order of the person's own that waits for money. CanPayOnline is false for a space without a card rail:
// the order is then paid at the space. #13665: PaidKopecks above zero is an order with a part of its price in — it has no lapse date (ShopOrderPaymentLapseWorker leaves it).
public sealed record StudentShopOrderDto(Guid OrderId, Guid TenantId, string What, string SpaceName, long DueKopecks, DateTimeOffset PayByUtc, bool CanPayOnline, long PaidKopecks = 0);

public sealed record StudentShopCheckout(OnlineCheckoutResult? Checkout, string? ErrorCode);

public interface IStudentShopOrderClient
{
    Task<IReadOnlyList<StudentShopOrderDto>> GetWaitingAsync(PlatformActorId person, CancellationToken cancellationToken);

    Task<StudentShopCheckout> PayAsync(PlatformActorId person, Guid tenantId, Guid orderId, string baseUrl, CancellationToken cancellationToken);

    // Null when the order was cancelled; otherwise the code of why it was not.
    Task<string?> CancelAsync(PlatformActorId person, Guid tenantId, Guid orderId, CancellationToken cancellationToken);
}
