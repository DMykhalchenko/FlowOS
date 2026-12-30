// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Component;

// #5623 — the first of three reminders in epic #5591. Owner ruling (2026-09-14): a person booked on an
// upcoming class is reminded 24h and 2h before it starts, on whichever channel they've already enabled
// (Telegram preferred over Email), and an unpaid booking gets this reminder too (Booking carries no
// payment state at all — nothing here can exclude one). Drives the sweeper directly (the PeriodicWorker is
// a thin timer around it), with a real RequestNotificationHandler over an in-memory unique-key store so the
// correlation-key dedup this sweep relies on for idempotency is exercised for real, not asserted about.
public sealed class ParticipantReminderSweeperTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task ConfirmedBookingStartingIn24Hours_RemindsOnTelegramWhenBound()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New());
        var client = Client.CreateLinked(tenantId, actorId, "student@example.com", "Student");
        var booking = ConfirmedBooking(tenantId, client.Id, slot.Id, slotStart);

        var h = new Harness([slot], [booking], [client]);
        h.HasTelegramBinding(tenantId, actorId);

        var sent = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(1, sent);
        var only = Assert.Single(h.Attempted);
        Assert.Equal(ParticipantReminderSweeper.TemplateKey, only.TemplateKey);
        Assert.Equal(NotificationChannel.Telegram, only.Channel);
        Assert.Equal($"actor:{actorId.Value}", only.RecipientRef);
        Assert.Equal($"{booking.Id.Value}:{ParticipantReminderSweeper.Stage24h}", only.CorrelationKey);
        // #6345 — the reminder opens the class it reminds about, not the feed.
        Assert.Equal($"/me/event/{slot.Id.Value}", only.Parameters[NotificationParameterKeys.TargetRoute]);
    }

    // D52-X25 (owner 24.11): the leader of a class with a booking is pushed once in the class «Зараз», 15 to 30 minutes ahead unless they picked another countdown (DEC-454); a host who is not the leader gets none.
    private static (ScheduleSlot Slot, StudioInstructor Leader, PlatformActorId LeaderActor, BookingAggregate Booking, Client Student) ALeadersClass(TenantId tenantId, DateTimeOffset start)
    {
        var leader = StudioInstructor.Create(tenantId, "Марія Бондар");
        var leaderActor = PlatformActorId.New();
        leader.LinkActor(leaderActor);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(start, start.AddHours(1)), 10, "yoga", HallId.New(), leader.Id);
        var student = Client.CreateLinked(tenantId, PlatformActorId.New(), "student@example.com", "Student");
        return (slot, leader, leaderActor, ConfirmedBooking(tenantId, student.Id, slot.Id, start), student);
    }

    [Fact]
    public async Task TheLeaderOfAClassStartingIn20Minutes_IsPushedOnce_AndARepeatSweepAddsNothing()
    {
        var tenantId = TenantId.New();
        var (slot, leader, leaderActor, booking, student) = ALeadersClass(tenantId, Now.AddMinutes(20));
        var h = new Harness([slot], [booking], [student], instructor: leader, deviceOwner: leaderActor);

        Assert.Equal(1, await h.Sweeper.SweepAsync(Now, CancellationToken.None));
        await h.Sweeper.SweepAsync(Now.AddMinutes(1), CancellationToken.None);

        var only = Assert.Single(h.Attempted, a => a.Channel == NotificationChannel.WebPush);
        Assert.Equal($"actor:{leaderActor.Value}", only.RecipientRef);
        Assert.Equal($"{slot.Id.Value}:{ParticipantReminderSweeper.StageLeader}", only.CorrelationKey);
    }

    // A tick that runs late must not skip a class that falls between two windows: two sweeps 17 minutes apart, the class 31 minutes after the first.
    [Fact]
    public async Task ALateTick_DoesNotSkipTheLeadersClass_AndItIsPushedOnce()
    {
        var tenantId = TenantId.New();
        var (slot, leader, leaderActor, booking, student) = ALeadersClass(tenantId, Now.AddMinutes(31));
        var h = new Harness([slot], [booking], [student], instructor: leader, deviceOwner: leaderActor);

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);
        await h.Sweeper.SweepAsync(Now.AddMinutes(17), CancellationToken.None);
        await h.Sweeper.SweepAsync(Now.AddMinutes(32), CancellationToken.None);

        Assert.Single(h.Attempted, a => a.Channel == NotificationChannel.WebPush);
    }

    [Theory]
    [InlineData(45)]
    [InlineData(120)]
    public async Task ALeadersClassFarAway_IsNotPushedYet(int minutes)
    {
        var tenantId = TenantId.New();
        var (slot, leader, leaderActor, booking, student) = ALeadersClass(tenantId, Now.AddMinutes(minutes));
        var h = new Harness([slot], [booking], [student], instructor: leader, deviceOwner: leaderActor);

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.DoesNotContain(h.Attempted, a => a.Channel == NotificationChannel.WebPush);
    }

    // DEC-454 (#13642): the push follows the leader's own countdown; a tick is 15 minutes, so it comes up to 15 minutes before the threshold.
    [Theory]
    [InlineData(CountdownThreshold.Minutes15, 29, true)]
    [InlineData(CountdownThreshold.Minutes15, 30, false)]
    [InlineData(CountdownThreshold.Minutes30, 44, true)]
    [InlineData(CountdownThreshold.Minutes30, 45, false)]
    [InlineData(CountdownThreshold.Minutes60, 74, true)]
    [InlineData(CountdownThreshold.Minutes60, 75, false)]
    [InlineData(CountdownThreshold.Off, 5, false)]
    [InlineData(null, 29, true)]
    [InlineData(null, 30, false)]
    public async Task TheLeadersPush_ComesAtTheirOwnCountdown(CountdownThreshold? picked, int minutesToStart, bool pushed)
    {
        var tenantId = TenantId.New();
        var (slot, leader, leaderActor, booking, student) = ALeadersClass(tenantId, Now.AddMinutes(minutesToStart));
        var h = new Harness([slot], [booking], [student], instructor: leader, deviceOwner: leaderActor);
        if (picked is { } threshold)
            h.PicksCountdown(leaderActor, threshold);

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(pushed ? 1 : 0, h.Attempted.Count(a => a.Channel == NotificationChannel.WebPush));
    }

    [Fact]
    public async Task ALeaderWhoShortensTheCountdownAfterThePush_IsNotPushedAgain()
    {
        var tenantId = TenantId.New();
        var (slot, leader, leaderActor, booking, student) = ALeadersClass(tenantId, Now.AddMinutes(60));
        var h = new Harness([slot], [booking], [student], instructor: leader, deviceOwner: leaderActor);
        h.PicksCountdown(leaderActor, CountdownThreshold.Minutes60);
        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        h.PicksCountdown(leaderActor, CountdownThreshold.Minutes15);
        await h.Sweeper.SweepAsync(Now.AddMinutes(45), CancellationToken.None);

        Assert.Single(h.Attempted, a => a.Channel == NotificationChannel.WebPush);
    }

    [Fact]
    public async Task ALeadersClassWithNoBooking_IsNotPushed()
    {
        var tenantId = TenantId.New();
        var (slot, leader, leaderActor, _, student) = ALeadersClass(tenantId, Now.AddMinutes(20));
        var h = new Harness([slot], [], [student], instructor: leader, deviceOwner: leaderActor);

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.DoesNotContain(h.Attempted, a => a.Channel == NotificationChannel.WebPush);
    }

    [Fact]
    public async Task ALeaderWithNoDevice_AndAClassWithNoLinkedLeader_AreNotPushed()
    {
        var tenantId = TenantId.New();
        var (slot, leader, _, booking, student) = ALeadersClass(tenantId, Now.AddMinutes(20));
        var noDevice = new Harness([slot], [booking], [student], instructor: leader);
        var unlinked = StudioInstructor.Create(tenantId, "Без акаунта");
        var other = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(Now.AddMinutes(20), Now.AddMinutes(80)), 10, "yoga", HallId.New(), unlinked.Id);
        var noLink = new Harness([other], [ConfirmedBooking(tenantId, student.Id, other.Id, Now.AddMinutes(20))], [student], instructor: unlinked, deviceOwner: PlatformActorId.New());

        await noDevice.Sweeper.SweepAsync(Now, CancellationToken.None);
        await noLink.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.DoesNotContain(noDevice.Attempted, a => a.Channel == NotificationChannel.WebPush);
        Assert.DoesNotContain(noLink.Attempted, a => a.Channel == NotificationChannel.WebPush);
    }

    // D52-P8 (owner 09.11 22:09): the reminder says WHERE — hall · the space's address · its «Уточнення» — because the person is about to leave; absent when nothing resolves.
    [Fact]
    public async Task Reminder_CarriesWhere_AsHallThenAddressThenClarification()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var hall = FlowOS.Modules.Scheduling.Domain.Entities.Hall.Create(tenantId, "Зал 1", capacity: 20);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", hall.Id);
        var client = Client.CreateLinked(tenantId, actorId, "student@example.com", "Student");
        var booking = ConfirmedBooking(tenantId, client.Id, slot.Id, slotStart);
        var tenant = FlowOS.Modules.Platform.Domain.Tenants.Tenant.Create(tenantId, "Простір", "prostir");
        tenant.ChangeAddress("owner", "вул. Сагайдачного, 12", "Київ", "2 поверх", null, Now);

        var h = new Harness([slot], [booking], [client], tenant, hall);
        h.HasTelegramBinding(tenantId, actorId);

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        var only = Assert.Single(h.Attempted);
        Assert.Equal("Зал 1 · вул. Сагайдачного, 12, Київ · 2 поверх", only.Parameters["Where"]);
    }

    // The control: nothing resolves (the hall and the tenant are unknown) — no «Де» is sent, and the reminder is still requested as before.
    // #7673 (R6) — the reminder of a confidential class names no class: the Subject and the lock screen are read on a shared device. The time and the way to the event stay.
    [Fact]
    public async Task Reminder_OfAConfidentialClass_NamesNoClass_AndStillTellsWhenAndWhere()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New());
        slot.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);
        var client = Client.CreateLinked(tenantId, actorId, "student@example.com", "Student");
        var booking = ConfirmedBooking(tenantId, client.Id, slot.Id, slotStart);

        var h = new Harness([slot], [booking], [client]);
        h.HasTelegramBinding(tenantId, actorId);

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        var only = Assert.Single(h.Attempted);
        Assert.False(only.Parameters.ContainsKey("ClassName"));
        Assert.False(only.Parameters.ContainsKey("Where"));
        Assert.True(only.Parameters.ContainsKey("When"));
        Assert.True(only.Parameters.ContainsKey(NotificationParameterKeys.TargetRoute));
    }

    [Fact]
    public async Task Reminder_WithNoPlaceToName_CarriesNoWhere_AndIsStillRequested()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New());
        var client = Client.CreateLinked(tenantId, actorId, "student@example.com", "Student");
        var booking = ConfirmedBooking(tenantId, client.Id, slot.Id, slotStart);

        var h = new Harness([slot], [booking], [client]);
        h.HasTelegramBinding(tenantId, actorId);

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        var only = Assert.Single(h.Attempted);
        Assert.False(only.Parameters.ContainsKey("Where"));
        Assert.Equal("Yoga", only.Parameters["ClassName"]);
    }

    [Fact]
    public async Task LinkedParticipantWithNoTelegramBinding_FallsBackToEmail()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage2hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New());
        var client = Client.CreateLinked(tenantId, actorId, "student@example.com", "Student");
        var booking = ConfirmedBooking(tenantId, client.Id, slot.Id, slotStart);

        var h = new Harness([slot], [booking], [client]);
        // No Telegram binding registered — HostChannelReachability filters it out, leaving only Email.

        var sent = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(1, sent);
        Assert.Equal(NotificationChannel.Email, Assert.Single(h.Attempted).Channel);
    }

    [Fact]
    public async Task TelegramOptedOut_FallsBackToEmailRatherThanSendingNothing()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New());
        var client = Client.CreateLinked(tenantId, actorId, "student@example.com", "Student");
        var booking = ConfirmedBooking(tenantId, client.Id, slot.Id, slotStart);

        var h = new Harness([slot], [booking], [client]);
        h.HasTelegramBinding(tenantId, actorId);
        // The person has a deliverable Telegram binding but opted the channel itself out — reachability
        // says "yes", the person's own preference says "no", and the sweeper must fall through to Email
        // rather than treating the domain refusal as a terminal failure.
        h.OptOut(actorId, NotificationChannel.Telegram);

        var sent = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(1, sent);
        Assert.Equal(NotificationChannel.Email, Assert.Single(h.Attempted).Channel);
    }

    [Fact]
    public async Task UnlinkedClient_IsRemindedOnEmailByClientRef()
    {
        var tenantId = TenantId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New());
        var client = Client.Create(tenantId, "First", "Last", "walkin@example.com", gdprConsentGiven: true);
        var booking = ConfirmedBooking(tenantId, client.Id, slot.Id, slotStart);

        var h = new Harness([slot], [booking], [client]);

        var sent = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(1, sent);
        var only = Assert.Single(h.Attempted);
        Assert.Equal(NotificationChannel.Email, only.Channel);
        Assert.Equal($"client:{client.Id.Value}", only.RecipientRef);
    }

    // #13694 — a child has no account: the reminder goes to the owner of the family membership, naming the child beside the class.
    [Fact]
    public async Task AChildsClass_IsRemindedToTheOwner_WithTheChildNamed()
    {
        var tenantId = TenantId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New());
        var owner = Client.Create(tenantId, "Olena", "Koval", "owner@example.com", gdprConsentGiven: true);
        var child = Client.Create(tenantId, "Marko", "Koval", gdprConsentGiven: true);
        var booking = ConfirmedBooking(tenantId, child.Id, slot.Id, slotStart);

        var h = new Harness([slot], [booking], [owner, child], memberships: FamilyMemberships.Of(tenantId, owner, child));

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        var only = Assert.Single(h.Attempted);
        Assert.Equal($"client:{owner.Id.Value}", only.RecipientRef);
        Assert.Equal("Yoga · Marko", only.Parameters["ClassName"]);
    }

    // #11922 — no address, no e-mail attempt: the row could only fail at dispatch and show in the bell as «Немає адреси для Email».
    [Fact]
    public async Task ClientWithNoEmailAddress_IsNotRemindedOnEmail()
    {
        var tenantId = TenantId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New());
        var client = Client.CreateLinked(tenantId, PlatformActorId.New(), null, "Student", phone: "+380671234567");
        var booking = ConfirmedBooking(tenantId, client.Id, slot.Id, slotStart);

        var h = new Harness([slot], [booking], [client]);

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.DoesNotContain(h.Attempted, a => a.Channel == NotificationChannel.Email);
    }

    [Fact]
    public async Task UnconfirmedBooking_IsNotReminded()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New());
        var client = Client.CreateLinked(tenantId, actorId, "student@example.com", "Student");
        // Requested, never Confirm()'d.
        var booking = BookingAggregate.Create(
            tenantId, new BookingClientId(client.Id.Value), new BookingSlotId(slot.Id.Value),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: slotStart, nowUtc: Now);

        var h = new Harness([slot], [booking], [client]);

        var sent = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    [Fact]
    public async Task RepeatSweepAtSameWindow_SendsNothingNew()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New());
        var client = Client.CreateLinked(tenantId, actorId, "student@example.com", "Student");
        var booking = ConfirmedBooking(tenantId, client.Id, slot.Id, slotStart);

        var h = new Harness([slot], [booking], [client]);

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);
        h.Attempted.Clear();

        // The window is 30 minutes wide, so a re-sweep a few minutes later still finds the same slot due
        // for the SAME stage — the correlation-key dedup, not the sweep's own bookkeeping, must hold the
        // line (mirrors the #5624 sibling's own idempotency test).
        var sent = await h.Sweeper.SweepAsync(Now.AddMinutes(5), CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    [Fact]
    public async Task DeliveredReminder_DoesNotResendOnTheNextSweep()
    {
        // #5719 — measured live on staging: the first sweep's row is DELIVERED (Requested -> Sent) between
        // sweeps, unlike RepeatSweepAtSameWindow_SendsNothingNew above, which never advances the row's
        // status and so cannot tell a fixed dedup from a broken one. This is the actual production sequence
        // (dispatcher delivers ~30s after the first sweep, well before the next tick 15 minutes later).
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New());
        var client = Client.CreateLinked(tenantId, actorId, "student@example.com", "Student");
        var booking = ConfirmedBooking(tenantId, client.Id, slot.Id, slotStart);

        var h = new Harness([slot], [booking], [client]);

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);
        h.MarkDelivered(ParticipantReminderSweeper.TemplateKey, $"{booking.Id.Value}:{ParticipantReminderSweeper.Stage24h}");
        h.Attempted.Clear();

        var sent = await h.Sweeper.SweepAsync(Now.AddMinutes(5), CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    [Fact]
    public async Task BothStagesAreIndependentlyIdempotent()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New());
        var client = Client.CreateLinked(tenantId, actorId, "student@example.com", "Student");
        var booking = ConfirmedBooking(tenantId, client.Id, slot.Id, slotStart);

        var h = new Harness([slot], [booking], [client]);

        // First sweep: only the 24h stage is due.
        var first = await h.Sweeper.SweepAsync(Now, CancellationToken.None);
        Assert.Equal(1, first);
        Assert.Equal(ParticipantReminderSweeper.Stage24h, ExtractStage(Assert.Single(h.Attempted).CorrelationKey));
        h.Attempted.Clear();

        // 22 hours later: the 2h stage is now due for the SAME booking — a different stage, so the
        // correlation-key dedup (which is per-stage) must let this one through despite the 24h reminder
        // having already fired for this exact booking.
        var second = await h.Sweeper.SweepAsync(Now + ParticipantReminderSweeper.Stage24hOffset - ParticipantReminderSweeper.Stage2hOffset, CancellationToken.None);
        Assert.Equal(1, second);
        Assert.Equal(ParticipantReminderSweeper.Stage2h, ExtractStage(Assert.Single(h.Attempted).CorrelationKey));
    }

    [Fact]
    public async Task WhenParameter_RendersInStudiosConfiguredTimeZone()
    {
        // #3058 — the acceptance condition: a tenant in a non-UTC zone must see the right REAL-WORLD hour,
        // not the raw UTC instant. StudioTime's default zone is Europe/Kyiv (docs/ui + AGENTS.md ruling).
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        // 2026-09-14T17:00:00Z is 20:00 in Kyiv (UTC+3, still summer DST-equivalent offset that date).
        var slotStartUtc = new DateTimeOffset(2026, 9, 14, 17, 0, 0, TimeSpan.Zero);
        var now = slotStartUtc - ParticipantReminderSweeper.Stage24hOffset - TimeSpan.FromMinutes(1);
        var slot = ScheduleSlot.CreateHistoricalFixture(
            tenantId, "Yoga", new TimeRange(slotStartUtc, slotStartUtc.AddHours(1)), 10, "yoga", HallId.New());
        var client = Client.CreateLinked(tenantId, actorId, "student@example.com", "Student");
        var booking = ConfirmedBooking(tenantId, client.Id, slot.Id, slotStartUtc, nowUtc: now);

        var h = new Harness([slot], [booking], [client]);
        h.HasTelegramBinding(tenantId, actorId);

        await h.Sweeper.SweepAsync(now, CancellationToken.None);

        var only = Assert.Single(h.Attempted);
        Assert.Contains("20:00", only.Parameters["When"]);
    }

    // #6978 / DEC-163 rule 4 — a reminder for an online class says so; one for an in-person class stays as it
    // was. Neither names the room or carries a link: the deep link into the event page is the way in.
    [Fact]
    public async Task ReminderForAnOnlineClass_SaysOnline_AndCarriesNoLink()
    {
        var tenantId = TenantId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(
            tenantId, "Yoga online", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", hallId: null,
            format: ClassFormat.Online, meetingLink: "https://zoom.us/j/123456789");
        slot.OpenBooking();
        var client = Client.CreateLinked(tenantId, PlatformActorId.New(), "student@example.com", "Student");
        var booking = ConfirmedBooking(tenantId, client.Id, slot.Id, slotStart);

        var h = new Harness([slot], [booking], [client]);
        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        var only = Assert.Single(h.Attempted);
        // The product default culture renders the word («онлайн»); the neutral one «Online» — either way it is
        // appended to the time after a separator, and nothing else about the room is.
        Assert.Matches(@"· (online|онлайн)$", only.Parameters["When"].ToLowerInvariant());
        Assert.DoesNotContain(only.Parameters.Values, v => v.Contains("zoom.us", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ReminderForAnInPersonClass_DoesNotMentionOnline()
    {
        var tenantId = TenantId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New());
        var client = Client.CreateLinked(tenantId, PlatformActorId.New(), "student@example.com", "Student");
        var booking = ConfirmedBooking(tenantId, client.Id, slot.Id, slotStart);

        var h = new Harness([slot], [booking], [client]);
        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        var only = Assert.Single(h.Attempted);
        Assert.DoesNotMatch("online|онлайн", only.Parameters["When"].ToLowerInvariant());
    }

    // #7480 — a practitioner's class in a rented hall is booked by the student's own actor under the hall's tenant.
    // There is no studio Client to resolve, and the reminder still reaches the person.
    [Fact]
    public async Task ConfirmedRentedHallBooking_RemindsTheActorDirectly_WithoutAStudioClient()
    {
        var tenantId = TenantId.New();
        var student = PlatformActorId.New();
        var slotStart = Now + ParticipantReminderSweeper.Stage24hOffset + TimeSpan.FromMinutes(5);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New());
        var rented = BookingAggregate.CreateForActorOnTenantSlot(
            student, tenantId, new BookingSlotId(slot.Id.Value), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: slotStart, nowUtc: Now);
        rented.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);

        var h = new Harness([slot], [rented], []);

        var sent = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(1, sent);
        Assert.Equal($"actor:{student.Value}", Assert.Single(h.Attempted).RecipientRef);
    }

    private static string ExtractStage(string correlationKey) => correlationKey.Split(':')[^1];

    private static BookingAggregate ConfirmedBooking(
        TenantId tenantId, CrmClientId clientId, ScheduleSlotId slotId, DateTimeOffset slotStartUtc,
        DateTimeOffset? nowUtc = null)
    {
        var booking = BookingAggregate.Create(
            tenantId, new BookingClientId(clientId.Value), new BookingSlotId(slotId.Value),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: slotStartUtc, nowUtc: nowUtc ?? DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        return booking;
    }

    private sealed class Harness
    {
        private readonly List<ScheduleSlot> _slots;
        private readonly List<BookingAggregate> _bookings;
        private readonly List<Client> _clients;
        private readonly Dictionary<(TenantId, PlatformActorId), TelegramIdentityBinding> _telegramBindings = [];
        private readonly Dictionary<(PlatformActorId, NotificationChannel), bool> _preferences = [];

        public List<(string TemplateKey, string RecipientRef, string CorrelationKey, NotificationChannel Channel, IReadOnlyDictionary<string, string> Parameters)> Attempted { get; } = [];
        public ParticipantReminderSweeper Sweeper { get; }
        public Action<string, string> MarkDelivered { get; private set; } = (_, _) => { };

        public Harness(IReadOnlyList<ScheduleSlot> slots, IReadOnlyList<BookingAggregate> bookings, IReadOnlyList<Client> clients, FlowOS.Modules.Platform.Domain.Tenants.Tenant? tenant = null, FlowOS.Modules.Scheduling.Domain.Entities.Hall? hall = null,
            StudioInstructor? instructor = null, PlatformActorId? deviceOwner = null, FlowOS.Modules.Memberships.Application.Queries.IMembershipRepository? memberships = null)
        {
            _slots = [.. slots];
            _bookings = [.. bookings];
            _clients = [.. clients];

            var slotRepo = Substitute.For<IScheduleSlotRepository>();
            var hallRepo = Substitute.For<FlowOS.Modules.Scheduling.Application.Queries.IHallRepository>();
            hallRepo.FindAsync(Arg.Any<HallId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(hall));
            var tenantRepo = Substitute.For<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();
            tenantRepo.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(tenant));

            slotRepo.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var from = ci.ArgAt<DateTimeOffset>(0);
                    var to = ci.ArgAt<DateTimeOffset>(1);
                    return (IReadOnlyList<ScheduleSlot>)_slots
                        .Where(s => s.ScheduledRange.StartUtc >= from && s.ScheduledRange.StartUtc < to)
                        .ToList();
                });

            var bookingRepo = Substitute.For<IBookingRepository>();
            bookingRepo.GetBySlotAsync(Arg.Any<TenantId>(), Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var slotId = ci.ArgAt<BookingSlotId>(1);
                    return (IReadOnlyList<BookingAggregate>)_bookings.Where(b => b.SlotId == slotId).ToList();
                });

            var clientRepo = Substitute.For<IClientRepository>();
            clientRepo.FindAsync(Arg.Any<CrmClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(ci => Task.FromResult(_clients.FirstOrDefault(c => c.Id == ci.ArgAt<CrmClientId>(0))));
            clientRepo.GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<CrmClientId>>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var ids = ci.ArgAt<IReadOnlyCollection<CrmClientId>>(1).ToHashSet();
                    return (IReadOnlyList<Client>)_clients.Where(c => ids.Contains(c.Id)).ToList();
                });

            var telegramBindings = Substitute.For<ITelegramIdentityBindingRepository>();
            telegramBindings.FindActiveByActorIdAsync(Arg.Any<TenantId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var key = (ci.ArgAt<TenantId>(0), ci.ArgAt<PlatformActorId>(1));
                    return _telegramBindings.TryGetValue(key, out var binding) ? binding : null;
                });
            var messengerBindings = Substitute.For<IMessengerIdentityBindingRepository>();
            var messengerPages = Substitute.For<IMessengerPageConnectionRepository>();
            var reachability = new HostChannelReachability(telegramBindings, messengerBindings, messengerPages);

            // A real (status-aware) store — the actual mechanism the sweep's idempotency rests on, not a
            // stand-in for it (mirrors #5624's harness). Mirrors NotificationRepository.ExistsForCorrelationAsync
            // exactly: a one-shot reminder template's row is a duplicate at ANY status (#5719); every other
            // template only while still Requested — a terminal Sent/Failed row must not block a resend.
            var store = new List<NotificationRequest>();
            var notifications = Substitute.For<INotificationRepository>();
            notifications.ExistsForCorrelationAsync(
                Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var templateKey = ci.ArgAt<string>(4);
                    var anyStatus = OneShotReminderTemplates.Contains(templateKey);
                    return store.Any(n =>
                        n.TenantId == ci.ArgAt<TenantId>(0) && n.RecipientRef == ci.ArgAt<string>(1)
                        && n.CorrelationKey == ci.ArgAt<string>(2) && n.Channel == ci.ArgAt<NotificationChannel>(3)
                        && n.TemplateKey == templateKey
                        && (anyStatus || n.Status == NotificationDeliveryStatus.Requested));
                });
            notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var r = ci.Arg<NotificationRequest>();
                    var isDuplicate = store.Any(n =>
                        n.TenantId == r.TenantId && n.RecipientRef == r.RecipientRef
                        && n.CorrelationKey == r.CorrelationKey && n.Channel == r.Channel
                        && n.TemplateKey == r.TemplateKey && n.Status == NotificationDeliveryStatus.Requested);
                    if (isDuplicate)
                        return Task.FromResult(false);
                    store.Add(r);
                    Attempted.Add((r.TemplateKey, r.RecipientRef, r.CorrelationKey, r.Channel, r.Parameters));
                    return Task.FromResult(true);
                });
            MarkDelivered = (templateKey, correlationKey) =>
                store.First(n => n.TemplateKey == templateKey && n.CorrelationKey == correlationKey)
                    .MarkSent("attempt-1", "msg-1", DateTimeOffset.UtcNow);

            var platformPreferences = ExplicitEmailOptIn.PlatformPreferences();
            platformPreferences.FindAsync(Arg.Any<PlatformActorId>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var key = (ci.ArgAt<PlatformActorId>(0), ci.ArgAt<NotificationChannel>(2));
                    // No entry = the person switched the channel on (DEC-336: an e-mail that is not mandatory is otherwise off by default).
                    var isEnabled = !_preferences.TryGetValue(key, out var chosen) || chosen;
                    return PlatformNotificationPreference.Create(key.Item1, ci.ArgAt<string>(1), key.Item2, isEnabled, isMandatory: false);
                });

            var request = new RequestNotificationHandler(
                notifications,
                ExplicitEmailOptIn.Preferences(),
                platformPreferences,
                Substitute.For<IQuietHoursRepository>(),
                Substitute.For<IDigestPreferenceRepository>(),
                Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

            var studioTime = new StudioTime(new ConfigurationBuilder().Build());

            var instructorRepo = Substitute.For<IStudioInstructorRepository>();
            if (instructor is not null)
                instructorRepo.FindAsync(instructor.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<StudioInstructor?>(instructor));

            Sweeper = new ParticipantReminderSweeper(
                slotRepo, bookingRepo, clientRepo, instructorRepo, new GetCountdownPreferenceHandler(_countdown), new HostPushRequester(request, PushDevices.For(deviceOwner), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
                reachability, new DispatchByUrgencyHandler(request, Substitute.For<IPushSubscriptionRepository>()), studioTime,
                new ClassWhereLine(hallRepo, tenantRepo, new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
                    Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
                    NullLoggerFactory.Instance))),
                new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
                    Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
                    NullLoggerFactory.Instance)),
                NullLogger<ParticipantReminderSweeper>.Instance,
                family: memberships is null ? null : new FamilyAddressee(memberships, clientRepo, bookingRepo));
        }

        private readonly ICountdownPreferenceRepository _countdown = Substitute.For<ICountdownPreferenceRepository>();

        public void PicksCountdown(PlatformActorId actorId, CountdownThreshold threshold)
            => _countdown.FindAsync(actorId, Arg.Any<CancellationToken>()).Returns(PlatformCountdownPreference.Create(actorId, threshold));

        public void HasTelegramBinding(TenantId tenantId, PlatformActorId actorId)
        {
            var binding = TelegramIdentityBinding.CreatePending(tenantId, telegramUserId: 999, telegramChatId: 12345, displayName: null, languageCode: null);
            binding.Activate(actorId);
            _telegramBindings[(tenantId, actorId)] = binding;
        }

        public void OptOut(PlatformActorId actorId, NotificationChannel channel)
            => _preferences[(actorId, channel)] = false;
    }
}
