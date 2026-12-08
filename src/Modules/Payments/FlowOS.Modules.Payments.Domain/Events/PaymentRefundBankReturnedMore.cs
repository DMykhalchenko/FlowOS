// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// D52-X73 п. 1 (#12415) — the bank says it returned more than a refund attempt asked. Raised once per attempt; PaymentId is the attempt's.
public sealed record PaymentRefundBankReturnedMore(
    TenantId TenantId, PaymentId PaymentId, long AskedKopecks, long ReturnedKopecks, DateTimeOffset OccurredAt);
