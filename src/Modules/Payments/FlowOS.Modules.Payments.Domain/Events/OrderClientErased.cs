// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #8697, data-retention.md → Payments ruling — the order was anonymised in place under an erasure request.
// The event is the record that it happened and deliberately names nobody: not the client it was, not the
// placeholder it became, not the text that was scrubbed.
public sealed record OrderClientErased(
    TenantId TenantId,
    OrderId OrderId,
    DateTimeOffset OccurredAt);
