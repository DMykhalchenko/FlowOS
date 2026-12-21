// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Pages.Notifications;

// D52-E8 (board EventDetailSheet): what the detail of one row of «Події» says — the type mark, «хто — що», «Подія · коли», the full text, the fact rows, and where the main key leads (only when the event has a
// subject). Built by the page from a notification or an action row; the panel only draws it.
public sealed record EventDetailModel(
    string Mark,
    string Title,
    string When,
    string? Body,
    IReadOnlyList<EventDetailFact> Facts,
    string? TargetHref,
    string? TargetLabel,
    Guid? HideNotificationId);

public sealed record EventDetailFact(string Label, string Value);
