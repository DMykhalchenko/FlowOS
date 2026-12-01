// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Web.Payments;

/// <summary>
/// #10937 H6 (board ActualHostOverpaid) — puts an over-settled order into its payee's «Потребує дії» (the studio's, or a practitioner's own, #11704): the money is held and has to be
/// given back, and a notification alone is read once and forgotten. Addressed to the SPACE (D24-Q9a), like a refund owed; the subject
/// is the ORDER, because no single payment is in RefundOwed — the excess is two independently completed settlements.
/// </summary>
/// <remarks>
/// Idempotent by <see cref="CreateActionItemHandler"/>: the same order never gets a second item, open or closed, so the next settlement
/// against it (or a redelivered outbox message) changes nothing. The same accepted limit as the notification, which is once per order, ever.
/// </remarks>
public sealed class OverSettledOrderActionItemWriter
{
    private readonly CreateActionItemHandler _create;
    private readonly TimeProvider _time;

    public OverSettledOrderActionItemWriter(CreateActionItemHandler create, TimeProvider time)
    {
        _create = create;
        _time = time;
    }

    // practitioner — the order's payee when it is not the studio (#11704): the row is then theirs.
    public async Task EnsureOpenAsync(TenantId tenantId, Guid orderId, PlatformActorId? practitioner, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        await _create.HandleAsync(
            new CreateActionItemCommand(
                tenantId,
                PractitionerMoney.RecipientOf(tenantId, practitioner),
                ActionItemType.OverSettled,
                ActionItemSubjectKind.Order,
                orderId,
                VisibleFromUtc: now,
                DeadlineUtc: null,
                ClassStartsAtUtc: null,
                Now: now),
            cancellationToken).ConfigureAwait(false);
    }
}
