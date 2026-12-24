// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ActionItems;

// Persisted as a string, so a value may be added anywhere.
public enum ActionItemType
{
    MarkAttendance,
    RefundOwed,
    TakeSeat,

    // «Оплата очікується» (A7, #7329): a booking whose order still owes money, for the space to chase. Opened by OrderCreated
    // (which carries the deadline, #7323), closed by the payment that settles it or by the lapse of the obligation.
    PaymentAwaiting,

    // «Підтвердити оренду» (D18-H1, #7360): a teacher asked for a window of a hall and the host has to answer. Opened by HallRentalRequested
    // while the request is still Pending, closed by its confirmation, decline or cancellation.
    HallRentalRequest,

    // «Приєднатися» (D17-O2, #7376): a confirmed booking on an online class, shown from 15 minutes before the start until the class ends.
    // Opened by BookingConfirmed, closed by BookingCancelled and by the lapse of its deadline. The host and the instructor see the same
    // action as «Відкрити»; the type does not change, only who holds it.
    JoinOnline,

    // «Підтвердити заняття» (DEC-249 D21-K1, #7422): a teacher asked to run a class in THIS studio, and the studio
    // has to answer «Підтвердити / Відхилити». Opened by SlotHostingRequestSent while the request is still Pending,
    // closed by its confirmation/decline/cancellation, and by the lapse of its deadline (the class start).
    SlotHostingRequest,

    // «Обрати новий час» (D52-R15, DEC-385, #7347): a class was moved after an alarm outlasted its space's threshold and the host has to choose the new
    // time. Opened by ClassMovedPending, closed by the new time (ClassNewTimeChosen) or by the class being cancelled. No deadline: nothing lapses, the
    // class waits. Addressed to the space, or — for a class with no studio — to the practitioner who owns it.
    MovedClass,

    // «Додайте адресу заняття» (INV-SCH-020, #8950): an in-person class with no studio was made before the rule and has no place, and its owner has to give it one.
    // Opened by the clock for such a class (not by an event: it exists already), closed by ClassPlaceSet or by the class being cancelled. No deadline. Addressed to
    // the practitioner who owns it — a class with no studio has no space.
    ClassPlace,

    // «Марія просить замінити» (DEC-255 D21-S3/K11, #7427): a host asked a TEACHER to take over a class or the rest of a series, and she has to answer
    // «Прийняти / Відмовитись» by a deadline. Opened by SubstitutionRequested, closed by her answer, the host withdrawing it, or the lapse of its deadline.
    SubstitutionRequest,

    // «Потрібна заміна» (DEC-255 D21-S4, #7427): a request to a teacher was declined or lapsed and the class still has no replacement — the host asks another or cancels.
    // Addressed to the space; the subject is the CLASS. Opened by SubstitutionDeclined / SubstitutionExpired, closed by SlotLeaderReplaced, by a new request for the same
    // class, or by the lapse of its deadline (the class start).
    LeaderNeeded,

    // «Марія Б. · Відповісти» (DEC-394, #9279): a teacher invited the student to the teacher's own class and the student has to answer «Прийняти / Відхилити» by the deadline.
    // Opened by BookingInvited, closed by the student's answer (BookingConfirmed / BookingInvitationDeclined), the teacher's withdrawal, or the lapse of the deadline
    // (BookingInvitationExpired). The recipient is the student, a person; the subject is the BOOKING that holds the seat. Appended — the type is persisted.
    ClassInvitation,

    // «Доступ · Простір Дихання» (DEC-257, board ActualAccessInvite, #9859): the owner of a space invited the person to administer it, and they answer by accepting. Opened by
    // SpaceAdministratorInvited, closed by SpaceInvitationAccepted or SpaceInvitationWithdrawn. The recipient is the person; the subject is the SpaceMember row that holds the invitation;
    // the item's tenant is the space. No deadline: an invitation does not lapse, the owner takes it back. Appended — the type is persisted.
    SpaceAccessInvitation,

    // «Вечірня віньяса · заміна · Переглянути» (DEC-255 D21-S5, #7432, board SubstStudent): the leader of a class a person booked was replaced AFTER they booked it, and they may stay or leave free
    // until it starts. Opened by SlotLeaderReplaced for each confirmed booking made before the change, closed by that booking being cancelled, the class being cancelled, or the lapse of its
    // deadline (the class start). The recipient is the booker (a CRM client or a person); the subject is the CLASS. Appended — the type is persisted.
    LeaderChanged,
    // «Відбій не надійшов · Завершити тривогу» (DEC-229 item 6, DEC-409, #10378, boards ActualAlarmUnended / DeskActualAlarmUnended): a space has been in an air alarm for three hours with no
    // all-clear. Opened by the alarm consumer's sweep, closed when the space leaves the alarm — by the map's all-clear, by a manual one, or by the host pressing the pill. Addressed to the
    // space; the subject is the SPACE (its tenant id). An alarm is never ended automatically: the host ends it. Appended — the type is persisted.
    AlarmUnended,

    // «Walk-in без відмітки · Відмітити · Скасувати» (DEC-362, #7921): a walk-in booking the host made was left without a presence mark ten minutes later — the process died between the two writes
    // (WalkInAdmissionClient) and there is no automatic rollback, because money may already be involved. Opened by the clock, closed by the mark, by the booking being cancelled, or by the
    // lapse of its deadline (the end of the class). Addressed to the space; the subject is the BOOKING. Appended — the type is persisted.
    WalkInUnmarked,

    // «Вечірня віньяса · Оксана Т. · переплата 300 ₴ · Записати» (#10937 H6, owner 2026-11-20, board ActualHostOverpaid): an order the studio has settled TWICE — its balance is below zero and the
    // difference is money the studio holds and has to give back. Opened by the settlement that tips the order negative (the same handlers that tell the host by notification), closed when the
    // difference is recorded as a refund and the balance reads zero again. Addressed to the space; the subject is the ORDER. No deadline: nothing lapses, the money waits. Appended — the type is persisted.
    OverSettled,

    // «Подвійна оплата після злиття» (#7486 layer 8c, owner 20.11, boards MergeDoublePay / DeskMergeDoublePay): the host merged two clients and BOTH had paid for the same class — the payment of the booking that
    // did not stay moved onto the order of the one that did, so that order now holds the money twice. Opened by PaymentMovedToOrderOnMerge (committed WITH the move, so a redelivery after a partial
    // failure cannot lose it), closed when a refund brings the order's balance back to zero or when the host keeps the difference as an overpayment (layer 8d). Addressed to the space; the
    // subject is the kept booking's ORDER. No deadline: the money waits. Appended — the type is persisted.
    MergeDoublePaid,

    // «Запит контактів · Відкрити · Не зараз» (DEC-422, D52-V3, #11042, boards ContactAsk / DeskContactAsk): a space or a teacher asked this person to open their contact. Addressed to the person (a platform actor, no space of their
    // own); the subject is the CONTACT REQUEST. Opened by ContactAsked, closed by the person's answer — «Відкрити» or «Не зараз» — and by nothing else. No deadline: an unanswered ask waits. Appended — the type is persisted.
    ContactAsk,

    // «Ваші контакти закриті · Відкрити» (DEC-422 item 7, D52-V4, D52-X7b, board ContactOpenOnce / ActualContact): the ONE-TIME offer to a person who closed their contact to teachers before the DEC-391 migration, to show it to the teachers they
    // train with. Addressed to the person; the subject is their STUDENT PROFILE. Opened by StudentContactOfferMade, closed by their answer — «Показати» or «Не зараз» — and by nothing else. Appended — the type is persisted.
    ContactOffer,

    // «Ірина Мороз · запит · Відповісти» (D52-X63l, #12147, board ActualSeekRequest): a request for a session addressed to this teacher. Addressed to the person, no tenant; the subject is the
    // SESSION INTEREST REQUEST. No deadline: the request expires by itself after 30 days and that closes the item. Appended — the type is persisted.
    SessionRequest,

    // «ср 19:00 · Інь-йога · Записатися» (D52-X63q, #12147 layer 15, board ActualSeekMatch): a class that matches the person's «Шукаю» request. Addressed to the person, no tenant;
    // the subject is the CLASS. The deadline is the class start; a booking closes it. Appended — the type is persisted.
    SeekMatch,

    // «Звукотерапія · Простір Дихання шукає · Переглянути» (D52-X63c, #12156, board SpaceSeekTeacherSheet): a space looks for a teacher of this person's discipline in their city. Addressed to the person, no tenant;
    // the subject is the TEACHER SEEK REQUEST. No deadline: the request expires by itself after 30 days and that closes the item; «Відгукнутися» closes it as done, «Не цікаво» as one the person put away. Appended — the type is persisted.
    TeacherSeekRequest,

    // «Марія Б. · Перенести заняття · Відповісти» (D52-X69, #12188): the space proposes to move the person's booking to another class and the person answers «Погодитись / Залишити як є»
    // by the deadline (two hours before the original class). Addressed to the person; the subject is the PROPOSAL booking that holds the seat in the new class. Opened by BookingTransferProposed,
    // closed by the person's answer (BookingConfirmed / BookingTransferDeclined), the space withdrawing it, or the lapse of the deadline (BookingTransferExpired). Appended — the type is persisted.
    BookingTransferProposal,

    // «Світлий зал · пропозиція · Переглянути» (D52-X63b, #12320, board HallOfferSheet): a host offered a hall to the teacher's request for one. Addressed to the person, no tenant; the subject is the HALL SEEK OFFER.
    // No deadline: the offer ends when the teacher answers it, when the request is booked through another offer, withdrawn or expired. Opened by HallSeekOfferMade. Appended — the type is persisted.
    HallSeekOffer,

    // «Камерний зал · Переглянути» (D52-X63x (4), #12375, board ActualHallSeekMatch): a hall that fits the teacher's request for one exists. Addressed to the person, no tenant; the subject is the HALL SEEK NOTICE
    // (one per request). No deadline: it closes with the request (withdrawn, expired, booked through an offer). Opened by HallSeekHallAvailable. Appended — the type is persisted.
    HallSeekMatch,

    // «Вечірня віньяса · записано 2 з 12 · провести / перенести / скасувати» (D50-S4, DEC-356 item 4, #7677, board ScnWarn): six hours before a class whose own minimum is not met, the leader and the
    // space are asked to decide. Addressed to each of them (a person; a class with no studio has only its owner); the subject is the CLASS. Opened by the low-attendance sweep, closed by the class
    // being cancelled, by the registered reaching the minimum, and by the lapse of its deadline (the class start). No dismissal of its own: the class sheet carries the three answers. Appended — the type is persisted.
    LowAttendance,

    // «Власність · Простір Дихання» (#13414, board ActualOwnershipOffer): the owner of a space offers it to this administrator. Addressed to the person; the subject is their SpaceMember row.
    // Closed by the answer or by the owner taking the offer back; a later offer to the same person opens it again. Appended — the type is persisted.
    SpaceOwnershipOffer,
}
