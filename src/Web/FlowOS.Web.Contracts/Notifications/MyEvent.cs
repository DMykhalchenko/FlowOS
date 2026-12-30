// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Pages.Notifications;

namespace FlowOS.Web.Notifications;

public enum MyEventKind
{
    Notification = 0,
    OpenAction = 1,
    ClosedAction = 2,
}

public enum EventDeliveryState
{
    Failed = 0,
    Retrying = 1,
    Undeliverable = 2,
    Pending = 3,
}

/// <summary>A delivery that needs attention, said in words, with the reasons that have a sentence of their own.</summary>
public sealed record EventDeliveryLine(EventDeliveryState State, string Text, IReadOnlyList<string> Reasons);

/// <summary>
/// One row of «Події» as it is read (#13850): the words are the host's, in the language of the reader, so the web and the app say an event the same way.
/// <c>Strong</c> is the bold part (who, when, what was done) and <c>Text</c> the light one. <c>Opens</c> says the row is a control: it opens its <c>Detail</c>, or leads to <c>Href</c> when it has none.
/// </summary>
public sealed record MyEvent(
    Guid Id,
    MyEventKind Kind,
    DateTimeOffset AtUtc,
    bool IsRead,
    string Tone,
    string? Glyph,
    string? Icon,
    string? Strong,
    string? Text,
    bool Dot,
    string? Pill,
    IReadOnlyList<EventDeliveryLine> Deliveries,
    bool Opens,
    string? ActionType = null,
    EventDetailModel? Detail = null,
    string? Href = null);
