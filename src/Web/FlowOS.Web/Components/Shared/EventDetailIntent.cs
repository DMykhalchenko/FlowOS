// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// Which step the class sheet opens into when it is opened by a swipe key (D15-W5, boards SwipeStudent, #8762). The key is only an accelerator (W1): the step is the one the sheet's own
// dock key opens, with the same gates — a key whose action the sheet would not offer opens the sheet plainly.
public enum EventDetailIntent
{
    None,
    Pay,
    Cancel,
    // The host's keys (D15-W4): «Відмітити» opens the roster, «Опублікувати» opens booking of a draft, «Скасувати» opens the cancellation of the class.
    Conduct,
    Publish,
    CancelClass,
    // «Продовжити» swipe key of a paused class in «Розклад» (D15-W4, #8762; D52-E14 folded SlotDetail into this sheet): the sheet opens and resumes the class, the same call as its dock key «Відновити».
    Resume,
    // «Прийняти оплату» of an unpaid booking (the host's row «Нагадати», board ActualHostUnpaidSheet): the sheet opens at the pay step of the booking named by IntentBookingId.
    AcceptPayment,
    // «Записати учня» opens the add-participant step of the dock's «Додати запис»; «Черга» brings the sheet's «У черзі» list into view (D15-W4, #8762 layer 10).
    AddStudent,
    Queue,
    // «Приєднатися» of «Потребує дії» (D17-O2, #10414): the sheet opens and joins the meeting at once — the join command, then the room — under the same guard as its dock key (the guarded read says Revealed).
    Join,
}
