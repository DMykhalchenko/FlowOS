// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Web.Notifications.ActionItems;

// What a row of «Потребує дії» opens (D14-G3, #7350): the details are in a sheet over the page the person is on — a panel from 768.
public enum ActionItemSheetKind
{
    /// <summary>The row has nothing to open yet (a payment that leads to no class).</summary>
    None,

    /// <summary>The class itself — the page's own class detail, not a sheet of the host.</summary>
    Class,

    /// <summary>«Додайте адресу заняття» (INV-SCH-020, #8950): the one thing asked is the address. A DETAIL pane.</summary>
    ClassPlace,

    /// <summary>An unpaid booking (bug #9021, board ActualHostUnpaidSheet): «Нагадати» and «Прийняти оплату».</summary>
    UnpaidBooking,

    /// <summary>A refund the studio owes (bug #10301, board RefundSheet): a class was cancelled after the payer had paid. The sheet is the one «Повернути кошти?» of the payments cell.</summary>
    RefundOwed,

    /// <summary>A teacher's invitation (DEC-394, board StudentInviteReceive): «Прийняти / Відхилити».</summary>
    ClassInvitation,

    /// <summary>A space's proposal to move the person's booking to another class (D52-X69, board EventMoveReceive): «Погодитись / Залишити як є».</summary>
    TransferProposal,

    /// <summary>The owner's invitation to administer a space (DEC-257, board AccessInviteReceive): «Прийняти».</summary>
    SpaceInvitation,

    /// <summary>#13414 — the offer of a space's ownership (board OwnershipReceive).</summary>
    SpaceOwnership,

    /// <summary>The studio's answer to a teacher's request to host a class (#7431 S6d, board HostingRequest).</summary>
    HostingRequest,

    /// <summary>A host's request to take a class over (DEC-255 D21-S3, #7432, board SubstReq): «Прийняти / Відмовитись».</summary>
    SubstitutionRequest,

    /// <summary>A teacher's request for a hall that waits for the studio (D16-R3, #11641, board RentRequest): «Підтвердити».</summary>
    HallRentalRequest,

    /// <summary>«Відбій не надійшов» (DEC-229 item 6, boards ActualAlarmUnended): nothing opens — the pill ends the alarm at once, with no sheet and no confirmation.</summary>
    AlarmUnended,

    /// <summary>«Потрібна заміна» (DEC-255 D21-S1/S4, #7432, boards Subst, ActualSubst): the host's sheet «Заміна викладача».</summary>
    LeaderNeeded,

    /// <summary>«Walk-in без відмітки» (DEC-362, #7921, boards ActualWalkInUnmarked / ActualWalkInUnmarkedSheet): the host's sheet «Скасувати запис» / «Відмітити».</summary>
    WalkInUnmarked,

    /// <summary>«Переплата» (#10937 H6, board ActualHostOverpaid): an order the studio settled twice — the sheet is the payments cell's own CreditDetail, whose key is «Записати повернення».</summary>
    OverSettled,

    /// <summary>«Подвійна оплата після злиття» (#7486 layer 8d, boards MergeDoublePay / DeskMergeDoublePay): a client merge left one booking paid twice — the sheet is the credit's own CreditDetail with the two payments and the keys «Повернути одну» / «Залишити як переплату».</summary>
    MergeDoublePaid,

    /// <summary>«Запит контактів» (DEC-422, D52-V3, #11042, boards ContactAsk / DeskContactAsk): who asks, the reason and the two answers «Відкрити» / «Не зараз» — the sheet itself is drawn by a later layer. The asker may be a teacher, and a teacher has no space, so the item carries no tenant.</summary>
    ContactAsk,

    /// <summary>«Викладачі не бачать ваших контактів» (DEC-422 item 7, D52-V4, D52-X7b, board ContactOpenOnce): the one-time offer to show the contact to the person's teachers — «Показати» or «Не зараз».</summary>
    ContactOffer,

    /// <summary>A request for a session (D52-X63l, board FeedInterestSheet): «Підтвердити» or «Відхилити».</summary>
    SessionRequest,

    /// <summary>«Простір Дихання шукає» (D52-X63c, #12156, board SpaceSeekTeacherSheet): a space looks for a teacher of the person's discipline in their city — «Відгукнутися» or «Не цікаво».</summary>
    TeacherSeekRequest,

    /// <summary>«Світлий зал · пропозиція» (D52-X63b, #12320, board HallOfferSheet): a host offered the person a hall for their request — «Забронювати» or «Відхилити».</summary>
    HallSeekOffer,

    /// <summary>«Камерний зал · Переглянути» (D52-X63x (4), #12375, board ActualHallSeekMatch): a hall fits the teacher's request. It opens no sheet — the row leads to the hall search (/practitioner/find-hall).</summary>
    HallSeekMatch,
}

// Which half of a page a host instance stands in: over the page, or as the detail of its master-detail.
public enum ActionItemSheetPane
{
    Sheet,
    Detail,
}

public static class ActionItemSheets
{
    // The order is the order the Actual page has always tried them in: the specific sheets first, the class last.
    public static ActionItemSheetKind KindOf(ActionItemRow row) => row switch
    {
        { Item: { Type: ActionItemType.AlarmUnended, TenantId: not null } } => ActionItemSheetKind.AlarmUnended,
        { Item: { Type: ActionItemType.RefundOwed, SubjectKind: ActionItemSubjectKind.Payment, TenantId: not null } } => ActionItemSheetKind.RefundOwed,
        { Item: { Type: ActionItemType.OverSettled, SubjectKind: ActionItemSubjectKind.Order, TenantId: not null } } => ActionItemSheetKind.OverSettled,
        { Item: { Type: ActionItemType.MergeDoublePaid, SubjectKind: ActionItemSubjectKind.Order, TenantId: not null } } => ActionItemSheetKind.MergeDoublePaid,
        { SlotId: not null, Item.Type: ActionItemType.ClassPlace } => ActionItemSheetKind.ClassPlace,
        { Item: { Type: ActionItemType.HallRentalRequest, SubjectKind: ActionItemSubjectKind.HallRentalRequest, TenantId: not null } } => ActionItemSheetKind.HallRentalRequest,
        { SlotId: not null, Item: { Type: ActionItemType.PaymentAwaiting, TenantId: not null } } => ActionItemSheetKind.UnpaidBooking,
        { Item.Type: ActionItemType.ClassInvitation } => ActionItemSheetKind.ClassInvitation,
        { Item: { Type: ActionItemType.BookingTransferProposal, SubjectKind: ActionItemSubjectKind.Booking } } => ActionItemSheetKind.TransferProposal,
        { Item: { Type: ActionItemType.ContactAsk, SubjectKind: ActionItemSubjectKind.ContactRequest } } => ActionItemSheetKind.ContactAsk,
        { Item: { Type: ActionItemType.ContactOffer, SubjectKind: ActionItemSubjectKind.StudentProfile } } => ActionItemSheetKind.ContactOffer,
        { Item: { Type: ActionItemType.SessionRequest, SubjectKind: ActionItemSubjectKind.SessionInterestRequest } } => ActionItemSheetKind.SessionRequest,
        { Item: { Type: ActionItemType.TeacherSeekRequest, SubjectKind: ActionItemSubjectKind.TeacherSeekRequest } } => ActionItemSheetKind.TeacherSeekRequest,
        { Item: { Type: ActionItemType.HallSeekOffer, SubjectKind: ActionItemSubjectKind.HallSeekOffer } } => ActionItemSheetKind.HallSeekOffer,
        { Item: { Type: ActionItemType.HallSeekMatch, SubjectKind: ActionItemSubjectKind.HallSeekNotice } } => ActionItemSheetKind.HallSeekMatch,
        { Item: { Type: ActionItemType.SpaceAccessInvitation, TenantId: not null } } => ActionItemSheetKind.SpaceInvitation,
        { Item: { Type: ActionItemType.SpaceOwnershipOffer, TenantId: not null } } => ActionItemSheetKind.SpaceOwnership,
        { RequestId: not null, Item: { Type: ActionItemType.SubstitutionRequest, TenantId: not null } } => ActionItemSheetKind.SubstitutionRequest,
        { SlotId: not null, Item: { Type: ActionItemType.LeaderNeeded, TenantId: not null } } => ActionItemSheetKind.LeaderNeeded,
        { SlotId: not null, Item: { Type: ActionItemType.WalkInUnmarked, TenantId: not null } } => ActionItemSheetKind.WalkInUnmarked,
        { SlotId: not null } => ActionItemSheetKind.Class,
        { RequestId: not null, Item.TenantId: not null } => ActionItemSheetKind.HostingRequest,
        _ => ActionItemSheetKind.None,
    };

    // Where the row of a matched hall leads: the hall search, the one place a teacher finds and books a free hall (the card of that hall is the next layer of #12375).
    public static string HallSeekMatchHref(Guid noticeId) => $"/practitioner/find-hall?seek={noticeId}";

    /// <summary>The kinds that are a pane of the page's master-detail rather than a sheet over it.</summary>
    public static bool IsDetail(ActionItemSheetKind kind) => kind is ActionItemSheetKind.ClassPlace;
}
