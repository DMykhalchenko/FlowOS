// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Notifications.ActionItems;

// One settled payment of the order a client merge left paid twice (#7486 layer 8d, boards MergeDoublePay / DeskMergeDoublePay): how it was paid and when. `IsDuplicate` is the payment settled
// LATER — the one «Повернути одну» pays back (owner 20.11); the sheet says «з дубля» on it.
public sealed record MergeDoublePayment(Guid PaymentId, long AmountKopecks, string? AcceptedMethod, string? Provider, DateTimeOffset SettledAtUtc, bool IsDuplicate);

// What the sheet of a «Подвійна оплата після злиття» row asks of the host's money and of the item itself. Each operation resolves its handlers from a fresh scope (ADR-0014): the sheet shares
// the circuit with the page and the payments cell, and two overlapping reads on one DbContext is #2453.
public interface IMergeDoublePaidClient
{
    /// <summary>The two settled payments of the order, the one settled first first.</summary>
    Task<IReadOnlyList<MergeDoublePayment>> GetPaymentsAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken);

    /// <summary>«Повернути одну»: the payment settled later is marked owed back and the merge item closes at once — the one «Повернути» item that follows is the only open item about this money.</summary>
    Task<PaymentDto> ReturnOneAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken);

    /// <summary>«Залишити як переплату»: the money stays on the order by agreement, and the item closes.</summary>
    Task KeepAsOverpaymentAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken);
}
