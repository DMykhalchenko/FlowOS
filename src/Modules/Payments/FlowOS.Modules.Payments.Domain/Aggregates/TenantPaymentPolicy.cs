// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Aggregates;

// #2949 — a studio's booking payment-timing policy. Unlike the sibling Payments aggregates
// (Payment, PaymentProviderConnection, StoredPaymentMethod), which each carry a dedicated surrogate
// Id, this is a SINGLETON per tenant — one policy per studio — so TenantId is its identity and there
// is no separate id value object. Absent row ⇒ the caller reads Off (GetPaymentTimingPolicyQuery
// defaults it), so a studio that never touched the setting behaves exactly as before (#2934).
public sealed class TenantPaymentPolicy : ITenantOwned
{
    public TenantId TenantId { get; private set; }
    public PaymentTimingPolicy TimingPolicy { get; private set; }

    // #3639 — what an expired online payment does to the seat it was reserving. #9065: only ReleaseOnExpiry exists now, so nothing
    // sets it and nothing reads it; the column stays (persisted by ordinal) and always holds 0.
    public PaymentExpirySeatPolicy ExpirySeatPolicy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    // Required by EF Core for materialization.
    private TenantPaymentPolicy() { }

    private TenantPaymentPolicy(TenantId tenantId, PaymentTimingPolicy timingPolicy, DateTimeOffset now)
    {
        TenantId = tenantId;
        TimingPolicy = timingPolicy;
        ExpirySeatPolicy = PaymentExpirySeatPolicy.ReleaseOnExpiry;
        UpdatedAt = now;
    }

    public static TenantPaymentPolicy Create(
        TenantId tenantId,
        PaymentTimingPolicy timingPolicy,
        DateTimeOffset now) =>
        new(tenantId, timingPolicy, now);

    public void SetTimingPolicy(PaymentTimingPolicy timingPolicy, DateTimeOffset now)
    {
        TimingPolicy = timingPolicy;
        UpdatedAt = now;
    }
}
