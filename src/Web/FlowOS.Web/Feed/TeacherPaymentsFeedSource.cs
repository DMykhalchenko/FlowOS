// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;

namespace FlowOS.Web.Feed;

// «Оплати» wearing the TEACHER facet (#6293) — the payee-scoped twin of PaymentsFeedSource. Merges
// Payment + Debt(outstanding) + Credit(over-settled), the same «one obligation is one row» law
// PaymentsFeedSource already applies (#3638/#4904) — but NOT RentCharge: rent is the LANDLORD's half
// of DEC-096 (a studio collecting from a practitioner), and a teacher wearing Teacher has no
// landlord-side analog to show here, only a tenant would.
internal sealed class TeacherPaymentsFeedSource
{
    private readonly ITeacherPaymentClient _payments;

    public TeacherPaymentsFeedSource(ITeacherPaymentClient payments)
    {
        _payments = payments;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        Guid actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var payments = await _payments.GetInWindowAsync(actorId, from, to, cancellationToken).ConfigureAwait(false);
        var debts = await _payments.GetOutstandingInWindowAsync(actorId, from, to, cancellationToken).ConfigureAwait(false);
        var credits = await _payments.GetOverSettledAsync(actorId, cancellationToken).ConfigureAwait(false);

        return payments.Select(p => (IEventFeedItem)new PaymentFeedItem(ToDto(p), p.StudioName))
            .Concat(debts.Where(d => !d.HasSettlementInFlight).Select(d => (IEventFeedItem)new DebtFeedItem(d)))
            .Concat(credits.Select(c => (IEventFeedItem)new CreditFeedItem(c)))
            .OrderByDescending(i => i.FeedTime)
            .ToList();
    }

    // Same reasoning as PaymentsFeedSource.ToDto — HostPaymentView carries no ClientId, so Guid.Empty
    // is inert here too, not a lossy conversion.
    private static PaymentDto ToDto(HostPaymentView view) => new(
        view.PaymentId, view.OrderId, ClientId: Guid.Empty, view.AmountKopecks,
        view.Description, view.Status, view.CreatedAt,
        view.CompletedAt, FailedAt: null, FailureCode: null,
        view.ClientDisplayName, view.AcceptedAt, view.AcceptedMethod,
        view.RefundedAt, view.RefundReason, view.RefundOwedAt, view.Kind, ReturnedKopecks: view.ReturnedKopecks);
}
