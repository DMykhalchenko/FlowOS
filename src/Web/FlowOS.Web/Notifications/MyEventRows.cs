// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.Components.Pages.Notifications;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications.ActionItems;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Notifications;

/// <summary>A row of «Події» with what it was made of: the page of the web opens the sheets of an action by the action itself.</summary>
public sealed record MyEventSource(MyEvent Row, NotificationDto? Notification = null, ActionItemRow? Action = null);

public interface IMyEventRows
{
    /// <summary>The notifications, the open actions and the closed ones as one list, newest first.</summary>
    IReadOnlyList<MyEventSource> Build(IReadOnlyList<NotificationDto> notifications, IReadOnlyList<ActionItemRow> open, IReadOnlyList<ActionItemRow> closed);

    EventDetailModel DetailOf(NotificationDto notification);

    EventDetailModel DetailOf(ActionItemRow row, bool done);
}

/// <summary>What «Події» says about each event, once for the page of the web and for the first-party API the app reads (#13850).</summary>
internal sealed class MyEventRows(
    IStringLocalizer<SharedResource> text, INotificationLabelResolver labels, IEmailTemplateResolver templates, StudioTime studioTime, TimeProvider clock) : IMyEventRows
{
    public IReadOnlyList<MyEventSource> Build(IReadOnlyList<NotificationDto> notifications, IReadOnlyList<ActionItemRow> open, IReadOnlyList<ActionItemRow> closed)
    {
        var deliveries = DeliveriesOf(notifications);
        return [.. notifications.Select(n => new MyEventSource(Row(n, deliveries[n.Id]), Notification: n))
            .Concat(open.Select(r => new MyEventSource(OpenRow(r), Action: r)))
            .Concat(closed.Select(r => new MyEventSource(ClosedRow(r), Action: r)))
            .OrderByDescending(e => e.Row.AtUtc)];
    }

    // D52-E8: the detail first; the destination is behind its main key. #4139 — the stored destination first: for the host-addressed booking keys the template key alone
    // cannot say where this recipient sees the slot, and dispatch already decided it.
    public EventDetailModel DetailOf(NotificationDto notification)
    {
        var (key, parameters) = (notification.TemplateKey, notification.LabelParameters);
        var target = NotificationTarget.Resolve(key, notification.TargetRoute);
        // D52-X45 (board EventDetailRental) — a confirmed rental leads to the class of its time while that time is ahead; otherwise to the rented spaces, as before.
        var createsClass = false;
        if (HallRentalPrefill.IsHref(target))
        {
            createsClass = HallRentalPrefill.IsStillAhead(target!, clock.GetUtcNow());
            if (!createsClass)
                target = HallRentalConfirmedNotificationHandler.SpacesRoute;
        }

        var facts = new List<EventDetailFact>(NotificationEventLine.Facts(key, parameters, text));
        if (key == ReleaseNotificationTemplateKeys.ReleasePublished)
            facts.AddRange(ReleaseChangeFacts(notification));

        var targetKey = createsClass ? "EventDetail.CreateClass"
            : key == ReleaseNotificationTemplateKeys.ReleasePublished ? "EventDetail.AllChanges"
            : key == HallRentalDeclinedNotificationHandler.TemplateKey ? "EventDetail.FindHall"
            : target is not null && (target.StartsWith("/me/event/", StringComparison.Ordinal) || parameters?.ContainsKey("ClassName") == true) ? "EventDetail.OpenClass"
            : "EventDetail.Open";

        return new EventDetailModel(
            GlyphOf(key),
            NotificationEventLine.Of(key, parameters, text)?.Title ?? labels.Label(key, parameters),
            KindAndTime(notification.RequestedAtUtc),
            NotificationEventLine.Body(key, parameters, text) ?? BodyOf(notification),
            facts,
            target,
            text[targetKey].Value,
            notification.Id);
    }

    // The detail of an action row (a class action with no sheet of its own, an informational «зроблено»): the same panel, the class only by its key.
    // D52-T1 (#11005): a closed row says what was done in one sentence and what it concerned beside it — never the open title and the verb glued with a dash.
    public EventDetailModel DetailOf(ActionItemRow row, bool done)
    {
        var facts = new List<EventDetailFact>();
        var context = done ? DoneContext(row) : row.Title;
        if (!string.IsNullOrWhiteSpace(context))
            facts.Add(new EventDetailFact(text["UnpaidBooking.What"].Value, context));

        return new EventDetailModel(
            "✓",
            done ? DoneSentence(row) : string.IsNullOrWhiteSpace(row.Title) ? text["EventDetail.Kind"].Value : row.Title,
            KindAndTime(row.Item.ClosedAtUtc ?? row.Item.ClassStartsAtUtc ?? row.Item.VisibleFromUtc),
            done ? $"{DoneSentence(row)}." : null,
            facts,
            row.SlotId is { } slot ? NotificationTarget.ForEvent(slot) : null,
            text["EventDetail.OpenClass"].Value,
            null);
    }

    private string KindAndTime(DateTimeOffset at) => $"{text["EventDetail.Kind"]} · {studioTime.ToDisplay(at).ToString("ddd, d MMM · HH:mm", CultureInfo.CurrentCulture)}";

    // D52-N13 (board WhatsNewSheet): the changes of the release for this person, one row each — the audience tag, then the text.
    private IEnumerable<EventDetailFact> ReleaseChangeFacts(NotificationDto notification)
    {
        if (notification.LabelParameters is null || !notification.LabelParameters.TryGetValue(ReleaseNotePublishedNotificationHandler.ChangesKey, out var raw))
            yield break;

        foreach (var line in raw.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t', 2);
            if (parts.Length == 2)
                yield return new EventDetailFact(text[parts[0] switch
                {
                    "studio" => "WhatsNew.TagStudio",
                    "practitioner" => "WhatsNew.TagPractitioner",
                    _ => "WhatsNew.TagClient",
                }].Value, parts[1]);
        }
    }

    // The template registry says what the email and the push say; a key that has no email template (a first-run nudge, a studio-side key) throws notification.email_template_missing — the detail then
    // has no body and shows the headline alone, rather than the page failing on a tap.
    private string? BodyOf(NotificationDto notification)
    {
        try
        {
            return templates.Resolve(notification.TemplateKey, notification.LabelParameters).Body;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private MyEvent Row(NotificationDto n, IReadOnlyList<EventDeliveryLine> deliveries)
    {
        var line = NotificationEventLine.Of(n.TemplateKey, n.LabelParameters, text);
        return new MyEvent(n.Id, MyEventKind.Notification, n.RequestedAtUtc, n.IsRead, MarkToneOf(n.TemplateKey), GlyphOf(n.TemplateKey), Icon: null,
            line?.Who, line is null ? labels.Label(n.TemplateKey, n.LabelParameters) : line.What, line?.Dot ?? false, Pill: null, deliveries, Opens: true);
    }

    // A live action: the tinted pill is the whole second half of the row, and it is there only while the action can still be taken.
    private MyEvent OpenRow(ActionItemRow row)
    {
        // D17-L2 / DEC-208: the word of money on a mark is ₴, not a card — a card reads as a payment that arrived (bug #9021).
        var money = row.Item.Type == ActionItemType.PaymentAwaiting;
        return new MyEvent(row.Item.Id, MyEventKind.OpenAction, row.Item.VisibleFromUtc, IsRead: true, ActionItemPresentation.Tone(row.Item, clock.GetUtcNow()),
            money ? "₴" : null, money ? null : ActionItemPresentation.Icon(row.Item.Type), WhenOf(row), row.Title, Dot: false,
            row.Pill ?? text[ActionItemPresentation.VerbKey(row.Item)].Value, [], row.IsControl, row.Item.Type.ToString());
    }

    // A closed action is an informational row (D14-H8): it happened, nothing is left to do — no pill, the time of its closing on the right.
    private MyEvent ClosedRow(ActionItemRow row) =>
        new(row.Item.Id, MyEventKind.ClosedAction, row.Item.ClosedAtUtc ?? row.Item.VisibleFromUtc, IsRead: true, "neutral", Glyph: null, "check",
            DoneSentence(row), DoneContext(row), Dot: false, Pill: null, [], Opens: true, row.Item.Type.ToString());

    // The sentence of a closed row, its first letter up.
    private string DoneSentence(ActionItemRow row)
    {
        var done = text[ActionItemPresentation.DoneKey(row.Item)].Value;
        return done.Length == 0 ? done : char.ToUpper(done[0], CultureInfo.CurrentCulture) + done[1..];
    }

    // What a closed row concerned: the class, the person, the request — and for an alarm that has passed the space and when it began (the open title says nothing a closed row should repeat).
    private string? DoneContext(ActionItemRow row) => row.Item.Type == ActionItemType.AlarmUnended
        ? string.Join(" · ", new[] { row.Note, string.Format(CultureInfo.CurrentCulture, text["MyNotifications.Action.AlarmFrom"].Value, studioTime.ToDisplay(ActionItemPresentation.AlarmSinceOf(row.Item)).ToString("HH:mm", CultureInfo.CurrentCulture)) }.Where(p => !string.IsNullOrWhiteSpace(p)))
        : row.Title;

    // The time of the class when the item has one, otherwise the deadline; today is the bare time, another day carries its weekday.
    private string? WhenOf(ActionItemRow row)
    {
        if (row.WhenText is { } named)
            return named;

        if ((row.Item.ClassStartsAtUtc ?? row.Item.DeadlineUtc) is not { } at)
            return null;

        var local = studioTime.ToDisplay(at);
        return local.ToString(local.Date == studioTime.Today ? "HH:mm" : "ddd HH:mm", CultureInfo.CurrentCulture);
    }

    // The tone of a notification's mark (boards Inbox, InboxDelivery): money that arrived is an offer (green), the rest is neutral. A delivery that failed is said by the quiet line under the row,
    // not by the mark — InboxDelivery draws the same marks as Inbox.
    private static string MarkToneOf(string templateKey) =>
        // Board InboxRefundOverpaid: the one payment row that is not good news is terracotta.
        templateKey == PaymentRefundOverpaidNotificationHandler.TemplateKey ? "urgent"
        : templateKey == RewardDiscountGrantedNotificationHandler.TemplateKey || templateKey.Contains("payment", StringComparison.Ordinal) ? "offer" : "neutral";

    // The glyph of a notification's mark (boards: «+», «₴», «×», «@»): money, a cancellation, an arrival, and a dot for the rest.
    private static string GlyphOf(string templateKey) => templateKey switch
    {
        _ when templateKey == ReleaseNotificationTemplateKeys.ReleasePublished => "✦",
        // Board InboxDiscount.
        _ when templateKey == RewardDiscountGrantedNotificationHandler.TemplateKey => "%",
        // Board InboxRefundOverpaid: money that went back, ahead of the «₴» of every other payment key.
        _ when templateKey == PaymentRefundOverpaidNotificationHandler.TemplateKey => "↩",
        _ when templateKey.Contains("payment", StringComparison.Ordinal) || templateKey.Contains("refund", StringComparison.Ordinal) => "₴",
        _ when templateKey.Contains("cancel", StringComparison.Ordinal) => "×",
        _ when templateKey.Contains("confirmed", StringComparison.Ordinal) || templateKey.Contains("notified", StringComparison.Ordinal)
               || templateKey.Contains("registered", StringComparison.Ordinal) || templateKey.Contains("promoted", StringComparison.Ordinal) => "+",
        _ => "•",
    };

    // #3672 — the delivery state, stated: a caption that only NAMED the channel read as «we sent you this on
    // Telegram» even when Telegram was precisely what had failed. Pending (Requested, no dispatcher verdict
    // yet) is said as pending rather than as delivered. #3711 — a failed or retrying line carries WHY, as
    // many distinct reasons as its channels localize to.
    // #12495 — the same failure is said once: when several rows carry an identical line (same state, channel and reasons), only the NEWEST row keeps it; the older rows show just their
    // time. A different channel, reason or state is a different line and stays. The key is the rendered text, which already holds the state and the channels.
    private Dictionary<Guid, IReadOnlyList<EventDeliveryLine>> DeliveriesOf(IReadOnlyList<NotificationDto> notifications)
    {
        var said = new HashSet<string>(StringComparer.Ordinal);
        var kept = new Dictionary<Guid, IReadOnlyList<EventDeliveryLine>>(notifications.Count);
        foreach (var n in notifications.OrderByDescending(n => n.RequestedAtUtc).ThenByDescending(n => n.Id))
            kept[n.Id] = [.. DeliveryLines(n).Where(l => said.Add($"{l.State}|{l.Text}|{string.Join("|", l.Reasons)}"))];

        return kept;
    }

    private IReadOnlyList<EventDeliveryLine> DeliveryLines(NotificationDto n) =>
        [.. n.AllDeliveries
            .GroupBy(StateOf)
            .Where(g => g.Key is not null)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var channels = string.Join(", ", g.Select(d => d.Channel).Distinct());
                var said = g.Key switch
                {
                    EventDeliveryState.Failed => text["MyNotifications.Delivery.Failed", channels],
                    EventDeliveryState.Retrying => text["MyNotifications.Delivery.Retrying", channels],
                    EventDeliveryState.Undeliverable => text["MyNotifications.Delivery.Undeliverable", channels],
                    _ => text["MyNotifications.Delivery.Pending", channels],
                };
                IReadOnlyList<string> reasons = g.Key is EventDeliveryState.Pending ? [] : [.. g.Select(d => FailureReason(d.FailureCode)).OfType<string>().Distinct()];
                return new EventDeliveryLine(g.Key!.Value, said, reasons);
            })];

    // #6412 — undeliverable is checked ahead of confirmed and pending, never merged with failed: "no address, never will be" is a different fact from "failed, retrying" or "delivered".
    // Null is a delivery that arrived, and it is not said.
    private static EventDeliveryState? StateOf(NotificationDeliveryDto delivery) => delivery switch
    {
        { DeliveryFailedForGood: true } => EventDeliveryState.Failed,
        { DeliveryRetrying: true } => EventDeliveryState.Retrying,
        { DeliveryUndeliverable: true } => EventDeliveryState.Undeliverable,
        { DeliveryConfirmed: true } => null,
        _ => EventDeliveryState.Pending,
    };

    // #3711 — a sentence when the code has one, nothing when it doesn't. `TryLocalize` is the honest
    // half: a code that isn't a registered domain error (or is null) returns false, and that renders no
    // reason line rather than the raw code (§8 — no technical values in the UI).
    private static string? FailureReason(string? failureCode) =>
        !string.IsNullOrWhiteSpace(failureCode) && DomainErrorLocalizer.TryLocalize(failureCode, out var reason) ? reason : null;
}
