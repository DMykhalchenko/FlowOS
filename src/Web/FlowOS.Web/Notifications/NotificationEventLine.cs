// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using System.Globalization;
using FlowOS.Web.Components.Pages.Notifications;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Notifications;

// D52-T1 / D52-E8 (boards DeskEvents, EventDetailSheet): a row of «Події» says WHO (bold) and WHAT (light) in one line, no dash and no colon; its detail says the full text as one sentence and one fact row per thing
// the event carries. The line is built only for the keys whose parameters name a person or a class; every other key keeps its label (Who = null, What = the label).
// Dot: the three host rows read «Name · what happened» (owner 2026-12-18, #13180): a name and these words side by side are not one sentence.
internal sealed record EventLine(string? Who, string What, bool Dot = false)
{
    public string Title => Who is null ? What : $"{Who} {(Dot ? "·" : "—")} {What}";
}

internal static class NotificationEventLine
{
    // Name: the person as signed; the resolvers write «—» for an unknown sender, which is never a name.
    private static string? Param(IReadOnlyDictionary<string, string>? parameters, string key) =>
        parameters is not null && parameters.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) && value != "—" ? value.Trim() : null;

    public static EventLine? Of(string templateKey, IReadOnlyDictionary<string, string>? parameters, IStringLocalizer<SharedResource> shared)
    {
        // D52-X73 п. 1 (board InboxRefundOverpaid): WHO is the bank, not a parameter of the event.
        if (templateKey == PaymentRefundOverpaidNotificationHandler.TemplateKey)
        {
            return Param(parameters, "Returned") is { } returned && Param(parameters, "Asked") is { } asked
                ? new EventLine(shared["Notifications.Row.Bank"].Value, string.Format(shared["Notifications.Row.ReturnedMore"].Value, returned, asked))
                : null;
        }

        // #13818 (board InboxDiscount): the bold part is the discount, not a person.
        if (templateKey == RewardDiscountGrantedNotificationHandler.TemplateKey)
        {
            return Param(parameters, "Percent") is { } percent && Param(parameters, "Space") is { } space && Param(parameters, "Until") is { } until
                ? new EventLine(shared["Notifications.Row.Discount", percent].Value, shared["Notifications.Row.DiscountOneClass", space, until].Value)
                : null;
        }

        var (key, whoParameter) = templateKey switch
        {
            "booking.host_notified" => ("Notifications.Row.Booked", "Name"),
            "booking.host_cancelled" => ("Notifications.Row.Cancelled", "Name"),
            "payment.host_received" => ("Notifications.Row.Paid", "Name"),
            "attendance.class.closed" => ("Notifications.Row.ClassClosed", "ClassName"),
            _ => (null, null),
        };

        if (key is null || Param(parameters, whoParameter!) is not { } who)
            return null;

        return new EventLine(who, shared[key].Value, Dot: whoParameter == "Name");
    }

    // The facts the event carries, in the board's order: the class, the amount, the way, the person.
    public static IReadOnlyList<EventDetailFact> Facts(string templateKey, IReadOnlyDictionary<string, string>? parameters, IStringLocalizer<SharedResource> shared)
    {
        var facts = new List<EventDetailFact>();
        void Add(string labelKey, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                facts.Add(new EventDetailFact(shared[labelKey].Value, value));
        }

        Add("EventDetail.Fact.Class", Param(parameters, "ClassName"));
        Add("EventDetail.Fact.Amount", templateKey == "payment.host_received" ? Param(parameters, "Price") : null);
        Add("EventDetail.Fact.Method", templateKey == "payment.host_received" ? MethodOf(parameters, shared) : null);
        Add("EventDetail.Fact.Who", templateKey is "booking.host_notified" or "booking.host_cancelled" or "payment.host_received" ? Param(parameters, "Name") : null);
        return facts;
    }

    // The full text of a payment as one sentence («Надійшла оплата за ваше заняття «Ранкова хатха» — 300 ₴ карткою.»); the parts the event does not carry are left out, never invented.
    public static string? Body(string templateKey, IReadOnlyDictionary<string, string>? parameters, IStringLocalizer<SharedResource> shared)
    {
        if (templateKey == PaymentRefundOverpaidNotificationHandler.TemplateKey)
            return Of(templateKey, parameters, shared) is { } line ? $"{line.Who} {line.What}." : null;

        if (templateKey == PrivacyNotificationTemplateKeys.DeletionSpaceReminder)
        {
            return Param(parameters, "Person") is { } person && Param(parameters, "Term") is { } term
                ? string.Format(CultureInfo.CurrentCulture, shared["Notifications.Body.PrivacyDeletionSpaceReminder"].Value, person, term)
                : null;
        }

        if (templateKey != "payment.host_received")
            return null;

        var className = Param(parameters, "ClassName");
        var price = Param(parameters, "Price");
        var method = MethodOf(parameters, shared);
        var text = className is null ? shared["Notifications.Body.Paid"].Value : string.Format(shared["Notifications.Body.PaidClass"].Value, className);
        if (price is not null)
            text += " — " + price + (method is null ? string.Empty : " " + method);

        return text + ".";
    }

    private static string? MethodOf(IReadOnlyDictionary<string, string>? parameters, IStringLocalizer<SharedResource> shared) =>
        Param(parameters, "Method") is { } method && shared[$"Notifications.Method.{method}"] is { ResourceNotFound: false } text ? text.Value : null;
}
