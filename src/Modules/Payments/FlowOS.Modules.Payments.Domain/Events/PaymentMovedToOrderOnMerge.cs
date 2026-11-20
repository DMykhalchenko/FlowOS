// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #7486 / DEC-277 item 5 — the host merged two clients and both had paid for the same class: the settlement of the booking that does not stay moves onto the order of the one that does, so
// that order reads «зібране двічі» and the money stays where the person can see it. Ids only; amount, status, kind and the provider reference are untouched.
public sealed record PaymentMovedToOrderOnMerge(
    TenantId TenantId,
    PaymentId PaymentId,
    OrderId PreviousOrderId,
    OrderId NewOrderId,
    DateTimeOffset OccurredAt);
