// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// D52-X32 — which of the four sounds a notification has. «Повідомлення» is not a notification request (D52-X30), so it is never answered here.
public sealed class EventSoundCatalogTests
{
    [Fact]
    public void APaymentReceivedByTheStudioSide_IsThePaymentChime() =>
        Assert.Equal(EventSound.Payment, EventSoundCatalog.SoundOf("payment.host_received", NotificationChannel.WebPush));

    [Theory]
    [InlineData("payment.host_refund_owed")]
    [InlineData("payment.host_over_settled")]
    [InlineData("payment.client_payment_reminder")]
    [InlineData("payment.client_checkout_abandoned")]
    public void OtherPaymentMatters_HaveNoSound(string key) =>
        Assert.Null(EventSoundCatalog.SoundOf(key, NotificationChannel.WebPush));

    [Theory]
    [InlineData("booking.host_notified")]
    [InlineData("booking.host_cancelled")]
    [InlineData("booking.host_seat_released")]
    [InlineData("attendance.host_registered_participant")]
    [InlineData("attendance.participant_added_after_close")]
    public void ABookingOrARosterChange_IsTheBookingTwoTone(string key) =>
        Assert.Equal(EventSound.Booking, EventSoundCatalog.SoundOf(key, NotificationChannel.WebPush));

    [Theory]
    [InlineData("booking.reminder.upcoming")]
    [InlineData("booking.reminder.leader")]
    public void AReminder_IsTheAttentionTwoTone(string key) =>
        Assert.Equal(EventSound.Attention, EventSoundCatalog.SoundOf(key, NotificationChannel.WebPush));

    [Theory]
    [InlineData("booking.class_new_time")]
    [InlineData("booking.leader_replaced")]
    [InlineData("booking.participant_cancelled")]
    [InlineData("class.cancelled_min_bookings")]
    [InlineData("class.low_attendance")]
    public void AChangeOrCancellation_IsAttention_OnlyWhenItHasAChannelBeyondTheApp(string key)
    {
        Assert.Equal(EventSound.Attention, EventSoundCatalog.SoundOf(key, NotificationChannel.WebPush));
        Assert.Null(EventSoundCatalog.SoundOf(key, NotificationChannel.InApp));
    }

    [Theory]
    [InlineData("attendance.class.closed")]
    [InlineData("booking.confirmed")]
    [InlineData("conversations.message_received")]
    [InlineData("no.such.key")]
    public void AMatterThatIsNotPushed_HasNoSound(string key) =>
        Assert.Null(EventSoundCatalog.SoundOf(key, NotificationChannel.WebPush));
}
