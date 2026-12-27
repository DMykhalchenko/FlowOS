// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #8685 — against a real Postgres, where ux_notification_requests_inapp_correlation (NULLS NOT DISTINCT, no status filter)
// is real: a shared placeholder would fail on the second erased recipient of one fan-out.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class ErasePersonNotificationsHandlerTests : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly OutboxFixture _db;

    public ErasePersonNotificationsHandlerTests(OutboxFixture db) => _db = db;

    private NotificationsDbContext Db() => new(new DbContextOptionsBuilder<NotificationsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static ErasePersonNotificationsHandler HandlerOn(NotificationsDbContext db) =>
        new(new NotificationErasureStore(db), new ActionItemRepository(db), new PushSubscriptionRepository(db), new DevicePushTokenRepository(db),
            new NotificationPreferenceRepository(db), new PlatformNotificationPreferenceRepository(db),
            new QuietHoursRepository(db), new DigestPreferenceRepository(db), new HiddenBannerRepository(db), new CountdownPreferenceRepository(db));

    private static Task EraseAsync(NotificationsDbContext db, PlatformActorId person) =>
        HandlerOn(db).HandleAsync(new ErasePersonNotificationsCommand(person), CancellationToken.None);

    private static NotificationRequest InApp(TenantId? tenant, PlatformActorId person, string correlation) =>
        NotificationRequest.Create(
            tenant, NotificationChannel.InApp, "release.note_published", $"actor:{person}", correlation, true, false,
            parameters: ImmutableDictionary<string, string>.Empty.Add("Name", "Олена"));

    [Fact]
    public async Task TwoRecipientsOfOneFanOut_AreBothAnonymised_WithoutCollidingOnTheInAppKey()
    {
        var first = PlatformActorId.New();
        var second = PlatformActorId.New();
        var correlation = $"release-{Guid.NewGuid()}";
        var tenant = TenantId.New();

        await using (var seed = Db())
        {
            seed.Notifications.Add(InApp(tenant, first, correlation));
            seed.Notifications.Add(InApp(tenant, second, correlation));
            await seed.SaveChangesAsync();
        }

        await using (var write = Db())
            await EraseAsync(write, first);
        await using (var write = Db())
            await EraseAsync(write, second);

        await using var read = Db();
        var rows = await read.Notifications.Where(n => n.CorrelationKey == correlation).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.StartsWith("erased:", r.RecipientRef));
        Assert.Equal(2, rows.Select(r => r.RecipientRef).Distinct().Count());
        Assert.All(rows, r => Assert.Empty(r.Parameters));
    }

    [Fact]
    public async Task OnlyTheErasedPersonsRowsChange_AndAnInFlightEmailKeepsItsAddress()
    {
        var erased = PlatformActorId.New();
        var other = PlatformActorId.New();
        var correlation = $"c-{Guid.NewGuid()}";
        var tenant = TenantId.New();
        var pending = NotificationRequest.Create(
            tenant, NotificationChannel.Email, "account.deleted", $"actor:{erased}", correlation, true, false,
            parameters: ImmutableDictionary<string, string>.Empty.Add(NotificationParameterKeys.RecipientAddress, "gone@example.com"));
        var sent = NotificationRequest.Create(tenant, NotificationChannel.Email, "booking.host_notified", $"actor:{erased}", correlation, true, false);
        sent.MarkSent("a1", "provider-1", Now);

        await using (var seed = Db())
        {
            seed.Notifications.Add(pending);
            seed.Notifications.Add(sent);
            seed.Notifications.Add(InApp(tenant, other, correlation));
            await seed.SaveChangesAsync();
        }

        await using (var write = Db())
            await EraseAsync(write, erased);

        await using var read = Db();
        var pendingAfter = await read.Notifications.SingleAsync(n => n.Id == pending.Id);
        Assert.Equal($"actor:{erased}", pendingAfter.RecipientRef);
        Assert.Equal("gone@example.com", pendingAfter.Parameters[NotificationParameterKeys.RecipientAddress]);
        var sentAfter = await read.Notifications.SingleAsync(n => n.Id == sent.Id);
        Assert.Equal($"erased:{sent.Id.Value}", sentAfter.RecipientRef);
        Assert.Null(sentAfter.ProviderMessageId);
        Assert.True(await read.Notifications.AnyAsync(n => n.RecipientRef == $"actor:{other}"));
    }

    [Fact]
    public async Task ActionItemsPushSubscriptionsAndPreferences_AreErased_TheOthersAreKept()
    {
        var erased = PlatformActorId.New();
        var other = PlatformActorId.New();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        await using (var seed = Db())
        {
            seed.ActionItems.Add(ActionItem.Create(tenantA, ActionItemRecipient.From(RecipientRef.ForActor(erased.Value)), ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Guid.NewGuid(), Now, Now));
            seed.ActionItems.Add(ActionItem.Create(null, ActionItemRecipient.From(RecipientRef.ForActor(erased.Value)), ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Guid.NewGuid(), Now, Now));
            seed.ActionItems.Add(ActionItem.Create(tenantA, ActionItemRecipient.From(RecipientRef.ForActor(other.Value)), ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Guid.NewGuid(), Now, Now));
            seed.PushSubscriptions.Add(PushSubscription.Register(erased, $"https://push.example.com/{Guid.NewGuid()}", "p", "a", null, Now));
            seed.PushSubscriptions.Add(PushSubscription.Register(other, $"https://push.example.com/{Guid.NewGuid()}", "p", "a", null, Now));
            seed.DevicePushTokens.Add(DevicePushToken.Register(erased, Guid.NewGuid(), DevicePushTokenProvider.Fcm, "erased-device", Now));
            seed.DevicePushTokens.Add(DevicePushToken.Register(other, Guid.NewGuid(), DevicePushTokenProvider.Apns, "other-device", Now));
            seed.NotificationPreferences.Add(NotificationPreference.Create(tenantA, $"actor:{erased}", "booking.confirmed", NotificationChannel.Email, true, false));
            seed.NotificationPreferences.Add(NotificationPreference.Create(tenantB, $"actor:{erased}", "booking.confirmed", NotificationChannel.Email, true, false));
            seed.PlatformNotificationPreferences.Add(PlatformNotificationPreference.Create(erased, "booking.confirmed", NotificationChannel.Email, true, false));
            seed.QuietHours.Add(PlatformQuietHours.Create(erased, true, new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC"));
            seed.CountdownPreferences.Add(PlatformCountdownPreference.Create(erased, CountdownThreshold.Off));
            seed.DigestPreferences.Add(PlatformDigestPreference.Create(erased, DigestCadence.Daily));
            seed.QuietHours.Add(PlatformQuietHours.Create(other, true, new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC"));
            seed.CountdownPreferences.Add(PlatformCountdownPreference.Create(other, CountdownThreshold.Off));
            await seed.SaveChangesAsync();
        }

        await using (var write = Db())
            await EraseAsync(write, erased);

        await using var read = Db();
        Assert.False(await read.ActionItems.AnyAsync(a => a.RecipientRef == $"actor:{erased}"));
        Assert.True(await read.ActionItems.AnyAsync(a => a.RecipientRef == $"actor:{other}"));
        Assert.False(await read.PushSubscriptions.AnyAsync(s => s.ActorId == erased));
        Assert.True(await read.PushSubscriptions.AnyAsync(s => s.ActorId == other));
        Assert.False(await read.DevicePushTokens.AnyAsync(t => t.ActorId == erased));
        Assert.True(await read.DevicePushTokens.AnyAsync(t => t.ActorId == other));
        Assert.False(await read.NotificationPreferences.AnyAsync(p => p.RecipientId == $"actor:{erased}"));
        Assert.False(await read.PlatformNotificationPreferences.AnyAsync(p => p.ActorId == erased));
        Assert.Null(await read.QuietHours.FirstOrDefaultAsync(q => q.ActorId == erased));
        Assert.Null(await read.CountdownPreferences.FirstOrDefaultAsync(p => p.ActorId == erased));
        Assert.Null(await read.DigestPreferences.FirstOrDefaultAsync(d => d.ActorId == erased));
        Assert.NotNull(await read.QuietHours.FirstOrDefaultAsync(q => q.ActorId == other));
        Assert.NotNull(await read.CountdownPreferences.FirstOrDefaultAsync(p => p.ActorId == other));
    }

    [Fact]
    public async Task CalledTwiceAgainstRealDatabase_SecondCallIsANoOp()
    {
        var person = PlatformActorId.New();
        var correlation = $"c-{Guid.NewGuid()}";

        await using (var seed = Db())
        {
            seed.Notifications.Add(InApp(TenantId.New(), person, correlation));
            seed.PushSubscriptions.Add(PushSubscription.Register(person, $"https://push.example.com/{Guid.NewGuid()}", "p", "a", null, Now));
            await seed.SaveChangesAsync();
        }

        await using (var first = Db())
            await EraseAsync(first, person);
        string placeholder;
        await using (var mid = Db())
            placeholder = (await mid.Notifications.SingleAsync(n => n.CorrelationKey == correlation)).RecipientRef;
        await using (var second = Db())
            await EraseAsync(second, person);

        await using var read = Db();
        Assert.Equal(placeholder, (await read.Notifications.SingleAsync(n => n.CorrelationKey == correlation)).RecipientRef);
        Assert.False(await read.PushSubscriptions.AnyAsync(s => s.ActorId == person));
    }
}
