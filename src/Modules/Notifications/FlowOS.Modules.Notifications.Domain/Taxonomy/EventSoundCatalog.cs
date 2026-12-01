// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// D52-X32 — which sound a notification has, read from the same catalog that decides what is pushed (PushEventCatalog), so a matter that is not pushed has no sound either. Pure and platform-defined.
//  - «Оплата»: a payment received by the studio side (the host and the leader);
//  - «Запис»: a new booking, a freed seat and a change of the group's roster;
//  - «Увага»: a reminder (the class is near) and a change or a cancellation of a class that is within 24 h — which is exactly a change that has a channel beyond the app: the Info class stays in the app and
//    the digest (PushEventCatalog.Urgency), so its request is InApp only and has no sound.
// «Повідомлення» is not here: a message is not a notification request (it stays out of the bell, D52-X30); its sound follows the message itself.
public static class EventSoundCatalog
{
    private const string PaymentReceived = "payment.host_received";

    public static EventSound? SoundOf(string templateKey, NotificationChannel channel) =>
        PushEventCatalog.TypeOf(templateKey) switch
        {
            PushEventType.Payment when templateKey == PaymentReceived => EventSound.Payment,
            PushEventType.Booking or PushEventType.Roster => EventSound.Booking,
            PushEventType.Reminder => EventSound.Attention,
            PushEventType.ClassChanges or PushEventType.Cancellation when channel != NotificationChannel.InApp => EventSound.Attention,
            _ => null,
        };
}
