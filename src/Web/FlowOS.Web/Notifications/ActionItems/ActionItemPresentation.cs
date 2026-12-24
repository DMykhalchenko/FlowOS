// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Web.Notifications.ActionItems;

// How a row of an action looks, said once for the two screens that list such rows — «Потребує дії» on «Актуальне» and «Події» (D14-G1, #7350): the glyph of its type mark, the tone
// of the mark, and the short verb of the pill. Two copies of this would drift the day a type is added.
public static class ActionItemPresentation
{
    public const string ToneUrgent = "urgent";
    public const string ToneOffer = "offer";
    public const string ToneNeutral = "neutral";

    public static string Icon(ActionItemType type) => type switch
    {
        ActionItemType.MarkAttendance or ActionItemType.WalkInUnmarked => "check",
        ActionItemType.RefundOwed or ActionItemType.OverSettled or ActionItemType.MergeDoublePaid => "refund",
        ActionItemType.TakeSeat => "spots",
        ActionItemType.HallRentalRequest => "room",
        ActionItemType.SlotHostingRequest => "schedule",
        ActionItemType.JoinOnline => "open_in_new",
        ActionItemType.MovedClass => "swap",
        ActionItemType.ClassPlace => "location-pin",
        ActionItemType.AlarmUnended => "bell",
        ActionItemType.ClassInvitation => "add",
        ActionItemType.BookingTransferProposal => "swap",
        ActionItemType.SpaceAccessInvitation or ActionItemType.SpaceOwnershipOffer => "key",
        ActionItemType.ContactAsk or ActionItemType.ContactOffer => "phone",
        ActionItemType.SessionRequest => "feedback",
        ActionItemType.SeekMatch => "add",
        ActionItemType.TeacherSeekRequest or ActionItemType.HallSeekOffer or ActionItemType.HallSeekMatch => "room",
        ActionItemType.SubstitutionRequest or ActionItemType.LeaderNeeded or ActionItemType.LeaderChanged => "swap",
        ActionItemType.LowAttendance => "schedule",
        _ => "info",
    };

    // Terracotta — urgent (a deadline within a day), green — an offer, neutral — the rest (D14-G1). A class that ended and was not marked, and a class moved after an alarm that waits for
    // a new time, are drawn terracotta by the boards (Actual, ActualMovedPending) whatever their deadline.
    public static string Tone(ActionItemDto item, DateTimeOffset now) => item.Type switch
    {
        ActionItemType.TakeSeat or ActionItemType.SeekMatch => ToneOffer,
        ActionItemType.ClassPlace or ActionItemType.MarkAttendance or ActionItemType.WalkInUnmarked or ActionItemType.MovedClass or ActionItemType.LeaderNeeded or ActionItemType.AlarmUnended or ActionItemType.OverSettled or ActionItemType.MergeDoublePaid => ToneUrgent,
        _ when item.DeadlineUtc is { } deadline && deadline - now < TimeSpan.FromDays(1) => ToneUrgent,
        _ => ToneNeutral,
    };

    // The resource key of the pill's verb.
    public static string VerbKey(ActionItemDto item) => item.Type switch
    {
        ActionItemType.MarkAttendance or ActionItemType.WalkInUnmarked => "Actual.Actions.Verb.Mark",
        ActionItemType.RefundOwed => "Actual.Actions.Verb.Refund",
        ActionItemType.OverSettled => "Actual.Actions.Verb.Record",
        ActionItemType.TakeSeat => "Actual.Actions.Verb.TakeSeat",
        ActionItemType.PaymentAwaiting => "Actual.Actions.Verb.Remind",
        ActionItemType.HallRentalRequest => "Actual.Actions.Verb.Confirm",
        ActionItemType.SlotHostingRequest => "Actual.Actions.Verb.Confirm",
        ActionItemType.JoinOnline when item.ForSpace => "Actual.Actions.Verb.Open",
        ActionItemType.JoinOnline => "Actual.Actions.Verb.Join",
        ActionItemType.MovedClass => "Actual.Actions.Verb.PickTime",
        ActionItemType.ClassPlace => "Actual.Actions.Verb.AddPlace",
        ActionItemType.AlarmUnended => "Actual.Actions.Verb.EndAlarm",
        ActionItemType.LeaderNeeded => "Actual.Actions.Verb.Replace",
        ActionItemType.LeaderChanged or ActionItemType.LowAttendance or ActionItemType.TeacherSeekRequest or ActionItemType.HallSeekOffer or ActionItemType.HallSeekMatch => "Actual.Actions.Verb.View",
        ActionItemType.ClassInvitation or ActionItemType.BookingTransferProposal or ActionItemType.SpaceAccessInvitation or ActionItemType.SpaceOwnershipOffer or ActionItemType.SubstitutionRequest or ActionItemType.ContactAsk or ActionItemType.SessionRequest => "Actual.Actions.Verb.Reply",
        ActionItemType.ContactOffer => "Actual.Actions.Verb.Show",
        ActionItemType.SeekMatch => "Actual.Actions.Verb.Book",
        _ => "Actual.Actions.Verb.Open",
    };

    // D52-T1 (#11005): a closed row is ONE sentence of what happened, in the past tense of the verb the open row carried («Відмітити» → «відмічено»); what it concerned goes on the second line, never glued
    // to it with a dash. Every ActionItemType has its own; DoneOther is only the fallback no value reaches (a test walks the enum and fails when one does). The status and who closed it decide what is TRUE:
    // an item that ran out of time did not get its thing done (a freed seat nobody took is not «місце взято»), and an alarm the host ended is not one that ended by itself.
    public static string DoneKey(ActionItemDto item)
    {
        // D52-X7c (board ActualContact): the two contact rows read «контакти відкрито» once opened and «відкладено» once the person put them off.
        if (item.Type is ActionItemType.ContactAsk or ActionItemType.ContactOffer && item.Status == ActionItemStatus.Expired && item.ClosedBy == ActionItemClosedBy.Person)
            return "MyNotifications.Action.DoneContactDeferred";

        if (item.Status == ActionItemStatus.Expired)
            return item.ClosedBy == ActionItemClosedBy.Person ? "MyNotifications.Action.DoneDismissed" : "MyNotifications.Action.DoneExpired";

        if (item.Status == ActionItemStatus.Declined)
            return "MyNotifications.Action.DoneDecline";

        return item.Type switch
        {
            ActionItemType.MarkAttendance or ActionItemType.WalkInUnmarked => "MyNotifications.Action.DoneMark",
            ActionItemType.RefundOwed => "MyNotifications.Action.DoneRefund",
            ActionItemType.OverSettled or ActionItemType.MergeDoublePaid => "MyNotifications.Action.DoneRecord",
            ActionItemType.TakeSeat => "MyNotifications.Action.DoneTakeSeat",
            ActionItemType.PaymentAwaiting => "MyNotifications.Action.DonePaid",
            ActionItemType.HallRentalRequest or ActionItemType.SlotHostingRequest => "MyNotifications.Action.DoneConfirm",
            ActionItemType.JoinOnline => "MyNotifications.Action.DoneJoinOnline",
            ActionItemType.MovedClass => "MyNotifications.Action.DoneMoved",
            ActionItemType.ClassPlace => "MyNotifications.Action.DonePlace",
            ActionItemType.ClassInvitation or ActionItemType.BookingTransferProposal or ActionItemType.SpaceAccessInvitation or ActionItemType.SpaceOwnershipOffer or ActionItemType.SubstitutionRequest or ActionItemType.SessionRequest => "MyNotifications.Action.DoneReply",
            ActionItemType.ContactAsk or ActionItemType.ContactOffer => "MyNotifications.Action.DoneContactOpened",
            ActionItemType.LeaderNeeded => "MyNotifications.Action.DoneLeaderFound",
            ActionItemType.LeaderChanged => "MyNotifications.Action.DoneLeaderChanged",
            ActionItemType.LowAttendance => "MyNotifications.Action.DoneLowAttendance",
            ActionItemType.SeekMatch => "MyNotifications.Action.DoneSeekMatch",
            ActionItemType.TeacherSeekRequest => "MyNotifications.Action.DoneTeacherSeek",
            ActionItemType.HallSeekOffer => "MyNotifications.Action.DoneHallSeekOffer",
            ActionItemType.HallSeekMatch => "MyNotifications.Action.DoneHallSeekMatch",
            ActionItemType.AlarmUnended => item.ClosedBy == ActionItemClosedBy.Person ? "MyNotifications.Action.DoneAlarmEnded" : "MyNotifications.Action.DoneAlarmClear",
            _ => "MyNotifications.Action.DoneOther",
        };
    }

    // The moment the alarm an «відбій не надійшов» item is about began: the sweeper opens the item UnendedAfter later, so its visible-from is that moment plus the threshold.
    public static DateTimeOffset AlarmSinceOf(ActionItemDto item) => item.VisibleFromUtc - FlowOS.Web.Scheduling.AlarmConsumerSweeper.UnendedAfter;
}
