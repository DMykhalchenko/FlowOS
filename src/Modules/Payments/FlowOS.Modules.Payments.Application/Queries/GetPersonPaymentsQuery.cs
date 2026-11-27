// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// A settlement row with the payee of its order: a Payment carries only a tenant, so who was paid is read through the order it settles.
public sealed record PersonSettlement(Payment Payment, ConnectionOwnerKind PayeeKind, Guid PayeeId);

// What a person sees of one payment of theirs. Paid: the money reached the payee. BeingRefunded: it is owed back, or a refund is in flight. Refunded: it went back.
public enum PersonPaymentStatus
{
    Paid,
    BeingRefunded,
    Refunded,
}

public sealed record PersonPaymentDto(
    Guid PaymentId,
    Guid TenantId,
    Guid OrderId,
    // When the money moved: the provider's confirmation, else the moment a host recorded it.
    DateTimeOffset AtUtc,
    string Description,
    long AmountKopecks,
    PersonPaymentStatus Status,
    SettlementKind Kind,
    PaymentProvider? Provider,
    string? AcceptedMethod,
    DateTimeOffset? RefundedAtUtc,
    string? RefundReason,
    ConnectionOwnerKind PayeeKind,
    Guid PayeeId,
    // #11072 — the trailing digits of the card the provider confirmed (monobank four, LiqPay two); null for cash, terminal, membership and an old row.
    string? CardLastDigits = null,
    // The reference of what was paid for, as the provider saw it (it may carry a retry suffix); the host reads which of its subjects it names.
    string OrderRef = "");

// #11061 — the student's «Мої оплати»: ONE read of every payment of a person, whichever space or teacher took it. Read only.
//
// What counts as a payment of theirs: a Charge or Cash row that settled (Completed or Accepted) and what became of it afterwards. A Pending, Failed or Expired row is an attempt that
// moved no money; a Comp, WriteOff or CreditOwed row is not money the person paid; a Refund-kind row is the way back of a Charge, and it is FOLDED into the Charge it reverses instead
// of listed on its own (the page shows a refunded payment as one struck row). A payment of a merged-away client needs no special path: the client merge repoints its rows onto the
// survivor (RepointPaymentRecordsOnClientsMerged), so the survivor's id finds them.
public sealed record GetPersonPaymentsQuery(PlatformActorId Person, IReadOnlyCollection<Guid> CrmClientIds);

public sealed class GetPersonPaymentsQueryHandler
{
    private readonly IPaymentRepository _payments;

    public GetPersonPaymentsQueryHandler(IPaymentRepository payments) => _payments = payments;

    public async Task<IReadOnlyList<PersonPaymentDto>> HandleAsync(GetPersonPaymentsQuery query, CancellationToken cancellationToken)
    {
        var settlements = await _payments.GetByPersonAsync(query.Person.Value, query.CrmClientIds, cancellationToken).ConfigureAwait(false);
        return Fold(settlements);
    }

    internal static IReadOnlyList<PersonPaymentDto> Fold(IReadOnlyList<PersonSettlement> settlements)
    {
        var refundInFlight = settlements
            .Where(s => s.Payment.Kind is SettlementKind.Refund && s.Payment.Status is PaymentStatus.Pending && s.Payment.RefundOfPaymentId is not null)
            .Select(s => s.Payment.RefundOfPaymentId!.Value)
            .ToHashSet();

        return settlements
            .Where(s => s.Payment.Kind is SettlementKind.Charge or SettlementKind.Cash)
            .Select(s => (Settlement: s, Status: StatusOf(s.Payment, refundInFlight)))
            .Where(x => x.Status is not null)
            .Select(x => ToDto(x.Settlement, x.Status!.Value))
            .OrderByDescending(d => d.AtUtc)
            .ThenBy(d => d.PaymentId)
            .ToList();
    }

    private static PersonPaymentStatus? StatusOf(Payment payment, HashSet<PaymentId> refundInFlight) => payment.Status switch
    {
        PaymentStatus.Refunded => PersonPaymentStatus.Refunded,
        PaymentStatus.RefundOwed => PersonPaymentStatus.BeingRefunded,
        PaymentStatus.Completed or PaymentStatus.Accepted =>
            refundInFlight.Contains(payment.Id) ? PersonPaymentStatus.BeingRefunded : PersonPaymentStatus.Paid,
        _ => null,
    };

    private static PersonPaymentDto ToDto(PersonSettlement s, PersonPaymentStatus status)
    {
        var p = s.Payment;
        return new PersonPaymentDto(
            p.Id.Value, p.TenantId.Value, p.OrderId.Value,
            p.CompletedAt ?? p.AcceptedAt ?? p.CreatedAt,
            p.Description, p.AmountKopecks, status, p.Kind, p.Provider, p.AcceptedMethod,
            p.RefundedAt, p.RefundReason, s.PayeeKind, s.PayeeId, p.CardLastDigits, p.ProviderOrderRef);
    }
}
