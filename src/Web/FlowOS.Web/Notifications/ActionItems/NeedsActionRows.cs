// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Web.Billing;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using FlowOS.Web.Profile;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Notifications.ActionItems;

public interface INeedsActionRows
{
    MyAction Of(ActionItemRow row);

    MyAction Of(TrustReflectionFeedItem reflection);

    MyAction Of(StudentMembershipView ending);

    MyAction Of(ProCardMissingRow cardMissing);

    MyAction Of(OnlinePaymentLimitReminder limit);

    MyAction Of(ProfileReminder profile);
}

/// <summary>What «Потребує дії» says about each thing that waits, once for the page of the web and for the first-party API the app reads (#13856).</summary>
internal sealed class NeedsActionRows(IStringLocalizer<SharedResource> text, StudioTime studioTime, TimeProvider clock) : INeedsActionRows
{
    private const string ToneLimit = "limit";

    public MyAction Of(ActionItemRow row)
    {
        var asks = WhoAsks(row);
        var refund = row.RefundKopecks is { } owed ? AdminMoneyDisplay.FormatCompact(owed) : null;
        return new(
            MyActionKind.Item, Tone(row.Item), Glyph(row.Item.Type), row.Item.Type == ActionItemType.TeacherSeekRequest ? "search" : ActionItemPresentation.Icon(row.Item.Type),
            When(row), asks ?? row.Title, row.Pill ?? text[ActionItemPresentation.VerbKey(row.Item)].Value,
            Opens: row.IsControl,
            Caption: Caption(row),
            Note: refund is null && asks is null ? Note(row) : null,
            Figure: refund,
            WordsFirst: asks is not null,
            ActionType: row.Item.Type.ToString());
    }

    // D20-T1 (#12046, board ActualReflect): «вчора 19:00 · Вечірня віньяса · як пройшло? · Відповісти» — the door to the sheet «Як пройшло?», while its window is open.
    // An olive ring with ✓: the class is done, only the answer is asked.
    public MyAction Of(TrustReflectionFeedItem reflection)
    {
        var ask = text["Actual.Reflect.Ask"].Value;
        return new(
            MyActionKind.Reflection, ActionItemPresentation.ToneOffer, "✓", null, ReflectionWhen(reflection),
            string.IsNullOrEmpty(reflection.ClassTitle) ? ask : $"{reflection.ClassTitle} · {ask}", text["Actual.Actions.Verb.Reply"].Value);
    }

    // D52-X44 (#13219, board ActualMembershipEnding): «А · Абонемент · лишилось 1 · Продовжити» — an amber ring. Read, not stored: it goes when the membership is bought again or has ended.
    public MyAction Of(StudentMembershipView ending) => new(
        MyActionKind.Membership, ToneLimit, text["Actual.Membership.Glyph"].Value, null, text["Actual.Membership.Name"].Value, EndingNote(ending),
        text[ending.PlanId is null ? "Actual.Membership.Open" : "Actual.Membership.Renew"].Value, Href: $"/me/memberships?membership={ending.MembershipId}");

    // #12093 (board ActualProNoCard): «Картки для Pro немає · додати до 14 січня · Тариф» — an amber ring with a card. Read, not stored: it goes with a new card or with Pro.
    public MyAction Of(ProCardMissingRow cardMissing) => new(
        MyActionKind.ProCard, ToneLimit, null, "card", null, text["Actual.CardMissing.Title"].Value, text["Actual.Limit.Tariff"].Value,
        Caption: text["Actual.CardMissing.Until", cardMissing.EndsAt.ToString("d MMMM", CultureInfo.CurrentCulture)].Value, Href: cardMissing.Href);

    // D52-X66c (#12216, board ActualProLimit80): «80% · 16 з 20 онлайн-оплат · Тариф» — an amber ring with the share of the month's limit. At the limit the row says «Вичерпано · 20 з 20»
    // and keeps the same action. Read, not stored: it goes with the new month and with Pro.
    public MyAction Of(OnlinePaymentLimitReminder limit)
    {
        var counter = text["Actual.Limit.Counter", limit.Used, limit.Limit].Value;
        return new(
            MyActionKind.PaymentLimit, ToneLimit, $"{limit.Percent}%", null,
            limit.IsReached ? text["Actual.Limit.Reached"].Value : counter, limit.IsReached ? counter : text["Actual.Limit.Name"].Value,
            text["Actual.Limit.Tariff"].Value, Href: limit.Href);
    }

    // D52-P11 (#10630, board ActualProfileTodo): «Профіль · 3 з 5 · Заповнити» — one row per role whose profile is not complete, until the person hides it in the checklist with
    // «Більше не нагадувати». The row opens the role's checklist where the card in «Меню» opens it.
    public MyAction Of(ProfileReminder profile) => new(
        MyActionKind.Profile, ActionItemPresentation.ToneNeutral, null, "profile", null, text["ProfileReminder.Title"].Value, text["ProfileReminder.Fill"].Value,
        Note: ProfileNote(profile), Href: profile.Href);

    // D17-L2 / DEC-208: the word of money on a disc is ₴, not a card — a card reads as a payment that arrived (bug #9021). #11760 (board ActualTeacherMoney): a refund owed is the same ring
    // with «↩» in it, the glyph «Оплати» draws for the same refund.
    private static string? Glyph(ActionItemType type) => type switch
    {
        ActionItemType.PaymentAwaiting or ActionItemType.OverSettled or ActionItemType.MergeDoublePaid => "₴",
        ActionItemType.RefundOwed => "↩",
        _ => null,
    };

    // #11760 (board ActualTeacherMoney): a refund owed is a terracotta ring on «Актуальне» only; the shared tone is what «Сповіщення» reads too, and no board asks that page for a terracotta refund.
    // Board SpaceSeekTeacherSheet: an amber ring with a magnifier, on «Актуальне» only, as the refund ring.
    private string Tone(ActionItemDto item) => item.Type switch
    {
        ActionItemType.RefundOwed => ActionItemPresentation.ToneUrgent,
        ActionItemType.TeacherSeekRequest => ToneLimit,
        _ => ActionItemPresentation.Tone(item, clock.GetUtcNow()),
    };

    // The time of the class when the item has one, otherwise the deadline; today is the bare time, another day carries its weekday.
    private string When(ActionItemRow row)
    {
        if (WhoAsks(row) is not null)
            return row.Title ?? string.Empty;

        if (row.WhenText is { } named)
            return named;

        var item = row.Item;
        if ((item.ClassStartsAtUtc ?? item.DeadlineUtc) is not { } at)
            return string.Empty;

        var local = studioTime.ToDisplay(at);
        var sameDay = local.Date == studioTime.Today;
        return local.ToString(sameDay ? "HH:mm" : "ddd HH:mm", CultureInfo.CurrentCulture);
    }

    // «19:00» today, «вчора 19:00» yesterday, otherwise the weekday — the start of the class (the seal time when the class could not be read).
    private string ReflectionWhen(TrustReflectionFeedItem item)
    {
        var local = studioTime.ToDisplay(item.ClassStartsAt ?? item.SealedAt);
        var culture = CultureInfo.CurrentCulture;
        var days = (studioTime.Today - local.Date).Days;
        return days switch
        {
            0 => local.ToString("HH:mm", culture),
            1 => $"{text["Inbox.Time.Yesterday"].Value} {local.ToString("HH:mm", culture)}",
            _ => local.ToString("ddd HH:mm", culture),
        };
    }

    // What is running out: the visits when that is what made it end soon, else the day.
    private string EndingNote(StudentMembershipView row) =>
        !row.IsUnlimited && row.RemainingVisits <= Membership.HolderEndingVisitsThreshold
            ? text["Actual.Membership.Left", row.RemainingVisits].Value
            : text["Actual.Membership.Until", row.ValidUntil.UtcDateTime.ToString("d MMM", CultureInfo.CurrentCulture)].Value;

    // «3 з 5» for the student (the board's row); a teacher's and a space's row name the role after the count, «4 з 6 · Викладання», so a narrow row cuts the name, never the number.
    private string ProfileNote(ProfileReminder profile)
    {
        var count = string.Format(CultureInfo.CurrentCulture, text["ProfileReminder.Count"].Value, profile.Done, profile.Total);
        var role = profile.Role switch
        {
            ProfileReminderRole.Teacher => text["ProfileReminder.Teacher"].Value,
            ProfileReminderRole.Space => string.IsNullOrWhiteSpace(profile.SpaceName) ? text["ProfileReminder.Space"].Value : profile.SpaceName,
            _ => null,
        };
        return role is null ? count : $"{count} · {role}";
    }

    // «Ірина Ш. · не оплачено, до 14:30» — the payer (when the studio knows who) and the deadline (when the studio set one); only an unpaid booking has one. The space before the time
    // is a non-breaking one (in the string), so «до 14:30» does not part at the end of a line.
    private string? Caption(ActionItemRow row)
    {
        // D52-X94 (board ActualSeekRequest, #12891): «вам» / «до Flow Studio» under «Ірина Мороз · запит».
        if (row.Item.Type == ActionItemType.SessionRequest)
            return string.IsNullOrWhiteSpace(row.Note) ? null : row.Note;

        // Board ActualWalkInUnmarked (#7921): «Ірина Ш. · без відмітки» — who came without a mark.
        if (row.Item.Type == ActionItemType.WalkInUnmarked)
            return AfterPayer(row, text["Actual.Actions.WalkInUnmarked"].Value);

        // Board ActualHostOverpaid (#10937 H6): «Оксана Т. · переплата 300 ₴» — who overpaid and by how much; no deadline, the money waits.
        if (row.Item.Type == ActionItemType.OverSettled)
            return row.OverpaidKopecks is { } overpaid ? AfterPayer(row, Format("Actual.Actions.Overpaid", AdminMoneyDisplay.FormatCompact(overpaid))) : null;

        // #7486 layer 8d: «Оксана Т. · оплачено двічі 350 ₴» — the amount is the one collected twice; the sheet names the two payments.
        if (row.Item.Type == ActionItemType.MergeDoublePaid)
            return row.OverpaidKopecks is { } doubled ? AfterPayer(row, Format("Actual.Actions.DoublePaid", AdminMoneyDisplay.FormatCompact(doubled))) : null;

        // #7486 layer 8d: the one refund item that follows «Повернути одну» says where the money came from (owner 20.11).
        if (row.Item.Type == ActionItemType.RefundOwed && row.Note is { Length: > 0 } fromDuplicate)
            return fromDuplicate;

        if (row.Item.Type != ActionItemType.PaymentAwaiting)
            return null;

        // #11783 (board ActualTeacherMoneyPartly) — a seat that has paid part of its price says what is still owed instead of «не оплачено».
        var left = row is { OrderAmountKopecks: not null, OwedKopecks: > 0 } ? AdminMoneyDisplay.FormatCompact(row.OwedKopecks.Value) : null;
        var state = (row.Item.DeadlineUtc, left) switch
        {
            ({ } deadline, null) => Format("Actual.Actions.UnpaidUntil", DeadlineText(deadline)),
            ({ } deadline, { } rest) => Format("Actual.Actions.PartlyUntil", rest, DeadlineText(deadline)),
            (null, null) => text["Actual.Actions.Unpaid"].Value,
            (null, { } rest) => Format("Actual.Actions.Partly", rest),
        };
        return AfterPayer(row, state);
    }

    private static string AfterPayer(ActionItemRow row, string state) => string.IsNullOrWhiteSpace(row.PayerName) ? state : $"{row.PayerName} · {state}";

    private string Format(string key, params object[] values) => string.Format(CultureInfo.CurrentCulture, text[key].Value, values);

    // #13513 (board ActualHostUnpaidLater): a pay-by that is not today names its day, as the class page does.
    private string DeadlineText(DateTimeOffset deadline)
    {
        var culture = CultureInfo.CurrentCulture;
        var local = studioTime.ToDisplay(deadline);
        var time = local.ToString("HH:mm", culture);
        return local.Date == studioTime.Today ? time : $"{local.ToString("ddd", culture)} {time}";
    }

    // #10559 (board DeskActualAlarmUnended): «Простір Дихання · тривога з 15:50» — the start is the space's alarm start, read where the sweeper reads it (#10636); a row that has none says the space alone.
    private string? Note(ActionItemRow row)
    {
        if (row.Item.Type != ActionItemType.AlarmUnended || string.IsNullOrWhiteSpace(row.Note))
            return null;

        return row.AlarmSince is { } since
            ? Format("Actual.Actions.AlarmSince", row.Note, studioTime.ToDisplay(since).ToString("HH:mm", CultureInfo.CurrentCulture))
            : row.Note;
    }

    // Board SpaceSeekTeacherSheet (#12375): «Звукотерапія  Простір Дихання шукає» — the discipline stands where a class's time does, who looks for it where the name does.
    private static string? WhoAsks(ActionItemRow row) => row.Item.Type == ActionItemType.TeacherSeekRequest && !string.IsNullOrWhiteSpace(row.Note) ? row.Note : null;
}
