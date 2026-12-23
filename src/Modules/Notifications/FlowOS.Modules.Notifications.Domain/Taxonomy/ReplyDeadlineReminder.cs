// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// DEC-267, #10483 — «Нагадування про відповідь»: a person is reminded once, shortly before the deadline of an ask that waits for their answer.
// The kinds are the action items that carry a reply-by deadline and are addressed to a person; the lead is fixed (owner 2026-12-23).
public static class ReplyDeadlineReminder
{
    public const string TemplateKey = "notifications.reply_deadline_reminder";

    public static readonly TimeSpan Lead = TimeSpan.FromHours(2);

    // The farthest ahead a reminder can be due: a window is shorter than a day, so a deadline inside it is reminded at most a day and the lead before it.
    public static readonly TimeSpan Horizon = TimeSpan.FromHours(24) + Lead;

    // Is the reminder of this deadline due now? Layer 1 sends it a lead before the deadline; a deadline that falls inside the person's quiet hours is reminded a lead
    // before the window STARTS (DEC-267), since inside it nothing is sent. An ask that came in while the window already holds past the deadline cannot be reminded
    // at all: whatever is requested now waits for the window to end, after the answer was due.
    public static bool IsDue(DateTimeOffset nowUtc, DateTimeOffset deadlineUtc, QuietHoursWindow? window)
    {
        if (deadlineUtc <= nowUtc)
            return false;

        var due = deadlineUtc - Lead;
        if (window is { } quiet)
        {
            if (quiet.Contains(nowUtc) && quiet.EndsAtUtc(nowUtc) >= deadlineUtc)
                return false;

            if (quiet.Contains(deadlineUtc))
            {
                var beforeTheWindow = quiet.StartsAtUtc(deadlineUtc) - Lead;
                if (beforeTheWindow < due)
                    due = beforeTheWindow;
            }
        }

        return due <= nowUtc;
    }

    public static readonly IReadOnlyList<ActionItemType> Types =
    [
        ActionItemType.SubstitutionRequest,
        ActionItemType.SlotHostingRequest,
        ActionItemType.ClassInvitation,
        ActionItemType.BookingTransferProposal,
    ];
}
