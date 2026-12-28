// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
using Microsoft.Extensions.Localization;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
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
    private readonly ITeacherMembershipSalesClient _sales;
    private readonly IReleaseFlagGate _release;
    private readonly ITeacherGiftSalesClient _gifts;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public TeacherPaymentsFeedSource(ITeacherPaymentClient payments, ITeacherMembershipSalesClient sales, IReleaseFlagGate release,
        ITeacherGiftSalesClient gifts, IStringLocalizer<PublicResource> localizer)
    {
        _payments = payments;
        _sales = sales;
        _release = release;
        _gifts = gifts;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        Guid actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var payments = await _payments.GetInWindowAsync(actorId, from, to, cancellationToken).ConfigureAwait(false);
        var debts = await _payments.GetOutstandingInWindowAsync(actorId, from, to, cancellationToken).ConfigureAwait(false);
        var credits = await _payments.GetOverSettledAsync(actorId, cancellationToken).ConfigureAwait(false);
        // #12666 (board TeacherPaymentsSale) — the teacher's own abonement sales waiting for the money. Not bounded by the window: an unpaid sale asks until it is accepted
        // or withdrawn, as a debt does. Dark behind Release.Memberships.TeacherSales.
        IReadOnlyList<TeacherSaleRow> sales = _release.IsEnabled(ReleaseFlags.MembershipsTeacherSales)
            ? await _sales.GetAwaitingAsync(new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false)
            : [];

        // #12603 — gift orders of the teacher's plans, asked for the same way. Dark behind Release.Memberships.TeacherGift.
        IReadOnlyList<TeacherGiftSaleRow> gifts = _release.IsEnabled(ReleaseFlags.MembershipsTeacherGift)
            ? await _gifts.GetAwaitingAsync(new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false)
            : [];

        return payments.Select(p => (IEventFeedItem)new PaymentFeedItem(ToDto(p), p.StudioName))
            .Concat(debts.Where(d => !d.HasSettlementInFlight).Select(d => (IEventFeedItem)new DebtFeedItem(d)))
            .Concat(credits.Select(c => (IEventFeedItem)new CreditFeedItem(c)))
            .Concat(sales.Select(s => (IEventFeedItem)new TeacherSaleFeedItem(s)))
            .Concat(gifts.Select(g => (IEventFeedItem)ToItem(g)))
            .OrderByDescending(i => i.FeedTime)
            .ToList();
    }

    // «Підтвердити оплату подарунка · 1 400 ₴» and «Ірина Мороз · 8 занять · кому: Марія» (a name cannot be declined, so it is not «для …»).
    private TeacherGiftSaleFeedItem ToItem(TeacherGiftSaleRow row)
    {
        var order = row.Order;
        var visits = order.IsUnlimited ? _localizer["TeacherPlans.Unlimited"].Value : ProfileMetaFormatter.Plural(_localizer, "TeacherPlans.Visits", order.VisitCount);
        var what = string.Format(CultureInfo.CurrentCulture, _localizer["TeacherGiftSale.ForWhom"].Value, visits, order.RecipientName);
        return new TeacherGiftSaleFeedItem(
            row,
            string.Format(CultureInfo.CurrentCulture, _localizer["TeacherGiftSale.Ask"].Value, AdminMoneyDisplay.FormatCompact(order.PriceKopecks).Replace(' ', '\u00A0')),
            row.BuyerName.Length > 0 ? $"{row.BuyerName} · {what}" : what);
    }

    // Same reasoning as PaymentsFeedSource.ToDto — HostPaymentView carries no ClientId, so Guid.Empty
    // is inert here too, not a lossy conversion.
    private static PaymentDto ToDto(HostPaymentView view) => new(
        view.PaymentId, view.OrderId, ClientId: Guid.Empty, view.AmountKopecks,
        view.Description, view.Status, view.CreatedAt,
        view.CompletedAt, FailedAt: null, FailureCode: null,
        view.ClientDisplayName, view.AcceptedAt, view.AcceptedMethod,
        view.RefundedAt, view.RefundReason, view.RefundOwedAt, view.Kind, view.Provider, view.TenantId, view.ReturnedKopecks, RefundDueKopecks: view.RefundDueKopecks);
}
