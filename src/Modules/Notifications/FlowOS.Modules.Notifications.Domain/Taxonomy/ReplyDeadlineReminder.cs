// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// DEC-267, #10483 — «Нагадування про відповідь»: a person is reminded once, shortly before the deadline of an ask that waits for their answer.
// The kinds are the action items that carry a reply-by deadline and are addressed to a person; the lead is fixed (owner 2026-12-23).
public static class ReplyDeadlineReminder
{
    public const string TemplateKey = "notifications.reply_deadline_reminder";

    public static readonly TimeSpan Lead = TimeSpan.FromHours(2);

    public static readonly IReadOnlyList<ActionItemType> Types =
    [
        ActionItemType.SubstitutionRequest,
        ActionItemType.SlotHostingRequest,
        ActionItemType.ClassInvitation,
        ActionItemType.BookingTransferProposal,
    ];
}
