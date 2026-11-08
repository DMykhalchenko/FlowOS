// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Aggregates;

/// <summary>
/// #9826 (D52-M5) — the fact that ONE extension of ONE membership was paid for. Memberships and Payments hold no reference to each other, so this is the
/// membership side of the link the order's opaque subject ref carries: a record per extension, keyed by the extension's own id.
///
/// <para><b>Not the extension itself.</b> <see cref="Membership.Extend"/> moves the end at once (the boards: the extension is saved, the payment follows);
/// this records that the money arrived. The key is the extension id, so a second confirmation of the same payment — the outbox delivers at least once, and a
/// second Payment row can settle one order — finds the record and creates none (D52-P1, and the primary key is the database's backstop).</para>
/// </summary>
public sealed class MembershipExtensionPayment : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    private MembershipExtensionPayment() { }

    public MembershipExtensionId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public MembershipId MembershipId { get; private set; }
    public long AmountKopecks { get; private set; }
    public DateTimeOffset PaidAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    public static MembershipExtensionPayment Record(
        TenantId tenantId, MembershipId membershipId, MembershipExtensionId extensionId, long amountKopecks, DateTimeOffset paidAt)
    {
        if (amountKopecks <= 0)
            throw new InvalidOperationException("membership.extension_payment_amount_invalid");

        var payment = new MembershipExtensionPayment
        {
            Id = extensionId,
            TenantId = tenantId,
            MembershipId = membershipId,
            AmountKopecks = amountKopecks,
            PaidAt = paidAt,
        };
        payment._events.Add(new MembershipExtensionPaid(tenantId, extensionId, membershipId, amountKopecks, paidAt));
        return payment;
    }
}
