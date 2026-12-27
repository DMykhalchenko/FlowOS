// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #6095, DEC-137 §4/§6 — against a real Postgres, including the cross-tenant query the unit-test
// fakes cannot exercise (NotificationPreferenceRepository.GetByRecipientAcrossTenantsAsync carries
// no tenant predicate at all) and the two single-row-per-actor platform tables keyed on ActorId.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class DropNotificationPreferencesOnMergeHandlerTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public DropNotificationPreferencesOnMergeHandlerTests(OutboxFixture db) => _db = db;

    private NotificationsDbContext Db() => new(new DbContextOptionsBuilder<NotificationsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    // DEC-137 §4: "the retired actor may be linked from more than one tenant's CRM" applies here too —
    // the tenant-scoped NotificationPreference rows live per tenant, and the drop must reach every one.
    [Fact]
    public async Task RetiredActorHasTenantScopedRowsInTwoTenants_BothAreDroppedSurvivorUntouched()
    {
        var survivorActorId = PlatformActorId.New();
        var retiredActorId = PlatformActorId.New();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        await using (var db = Db())
        {
            db.NotificationPreferences.Add(NotificationPreference.Create(
                tenantA, $"actor:{retiredActorId}", "booking.confirmed", NotificationChannel.Email, isEnabled: true, isMandatory: false));
            db.NotificationPreferences.Add(NotificationPreference.Create(
                tenantB, $"actor:{retiredActorId}", "booking.confirmed", NotificationChannel.Email, isEnabled: true, isMandatory: false));
            db.NotificationPreferences.Add(NotificationPreference.Create(
                tenantA, $"actor:{survivorActorId}", "booking.confirmed", NotificationChannel.Email, isEnabled: false, isMandatory: false));
            await db.SaveChangesAsync();
        }

        await using (var write = Db())
        {
            var handler = new DropNotificationPreferencesOnMergeHandler(
                new NotificationPreferenceRepository(write),
                new PlatformNotificationPreferenceRepository(write),
                new QuietHoursRepository(write),
                new DigestPreferenceRepository(write),
                new HiddenBannerRepository(write),
                new CountdownPreferenceRepository(write));
            await handler.HandleAsync(
                new DropNotificationPreferencesOnMergeCommand(survivorActorId.Value, retiredActorId.Value), CancellationToken.None);
        }

        await using var read = Db();
        Assert.False(await read.NotificationPreferences.AnyAsync(p => p.RecipientId == $"actor:{retiredActorId}"));
        Assert.True(await read.NotificationPreferences.AnyAsync(p =>
            p.TenantId == tenantA && p.RecipientId == $"actor:{survivorActorId}" && !p.IsEnabled));
    }

    // The three platform-scoped (IPlatformOwned) tables — DEC-137 §4's "tenant-neutral platform scope"
    // heading is exactly these.
    [Fact]
    public async Task RetiredActorHasAllThreePlatformScopedRows_AllAreDroppedSurvivorUntouched()
    {
        var survivorActorId = PlatformActorId.New();
        var retiredActorId = PlatformActorId.New();

        await using (var db = Db())
        {
            db.PlatformNotificationPreferences.Add(PlatformNotificationPreference.Create(
                retiredActorId, "booking.confirmed", NotificationChannel.Email, isEnabled: true, isMandatory: false));
            db.PlatformNotificationPreferences.Add(PlatformNotificationPreference.Create(
                survivorActorId, "booking.confirmed", NotificationChannel.Email, isEnabled: false, isMandatory: false));
            db.QuietHours.Add(PlatformQuietHours.Create(retiredActorId, isEnabled: true, new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC"));
            db.CountdownPreferences.Add(PlatformCountdownPreference.Create(retiredActorId, CountdownThreshold.Minutes15));
            db.QuietHours.Add(PlatformQuietHours.Create(survivorActorId, isEnabled: false, new TimeOnly(23, 0), new TimeOnly(6, 0), "UTC"));
            db.CountdownPreferences.Add(PlatformCountdownPreference.Create(survivorActorId, CountdownThreshold.Minutes15));
            db.DigestPreferences.Add(PlatformDigestPreference.Create(retiredActorId, DigestCadence.Daily));
            db.DigestPreferences.Add(PlatformDigestPreference.Create(survivorActorId, DigestCadence.Off));
            await db.SaveChangesAsync();
        }

        await using (var write = Db())
        {
            var handler = new DropNotificationPreferencesOnMergeHandler(
                new NotificationPreferenceRepository(write),
                new PlatformNotificationPreferenceRepository(write),
                new QuietHoursRepository(write),
                new DigestPreferenceRepository(write),
                new HiddenBannerRepository(write),
                new CountdownPreferenceRepository(write));
            await handler.HandleAsync(
                new DropNotificationPreferencesOnMergeCommand(survivorActorId.Value, retiredActorId.Value), CancellationToken.None);
        }

        await using var read = Db();
        Assert.False(await read.PlatformNotificationPreferences.AnyAsync(p => p.ActorId == retiredActorId));
        Assert.True(await read.PlatformNotificationPreferences.AnyAsync(p => p.ActorId == survivorActorId && !p.IsEnabled));
        Assert.Null(await read.QuietHours.FirstOrDefaultAsync(q => q.ActorId == retiredActorId));
        Assert.Null(await read.CountdownPreferences.FirstOrDefaultAsync(p => p.ActorId == retiredActorId));
        Assert.NotNull(await read.QuietHours.FirstOrDefaultAsync(q => q.ActorId == survivorActorId));
        Assert.NotNull(await read.CountdownPreferences.FirstOrDefaultAsync(p => p.ActorId == survivorActorId));
        Assert.Null(await read.DigestPreferences.FirstOrDefaultAsync(p => p.ActorId == retiredActorId));
        Assert.NotNull(await read.DigestPreferences.FirstOrDefaultAsync(p => p.ActorId == survivorActorId));
    }

    // DEC-137 §6: safe to run twice against the real database — a redelivery of the same
    // PlatformAccountsMerged finds nothing left in any of the four tables and no-ops without error.
    [Fact]
    public async Task CalledTwiceAgainstRealDatabase_SecondCallIsANoOp()
    {
        var survivorActorId = PlatformActorId.New();
        var retiredActorId = PlatformActorId.New();
        var tenant = TenantId.New();

        await using (var db = Db())
        {
            db.NotificationPreferences.Add(NotificationPreference.Create(
                tenant, $"actor:{retiredActorId}", "booking.confirmed", NotificationChannel.Email, isEnabled: true, isMandatory: false));
            db.PlatformNotificationPreferences.Add(PlatformNotificationPreference.Create(
                retiredActorId, "booking.confirmed", NotificationChannel.Email, isEnabled: true, isMandatory: false));
            db.QuietHours.Add(PlatformQuietHours.Create(retiredActorId, isEnabled: true, new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC"));
            db.CountdownPreferences.Add(PlatformCountdownPreference.Create(retiredActorId, CountdownThreshold.Minutes15));
            db.DigestPreferences.Add(PlatformDigestPreference.Create(retiredActorId, DigestCadence.Daily));
            await db.SaveChangesAsync();
        }

        var command = new DropNotificationPreferencesOnMergeCommand(survivorActorId.Value, retiredActorId.Value);

        await using (var firstCall = Db())
        {
            var handler = new DropNotificationPreferencesOnMergeHandler(
                new NotificationPreferenceRepository(firstCall),
                new PlatformNotificationPreferenceRepository(firstCall),
                new QuietHoursRepository(firstCall),
                new DigestPreferenceRepository(firstCall),
                new HiddenBannerRepository(firstCall),
                new CountdownPreferenceRepository(firstCall));
            await handler.HandleAsync(command, CancellationToken.None);
        }

        await using (var secondCall = Db())
        {
            var handler = new DropNotificationPreferencesOnMergeHandler(
                new NotificationPreferenceRepository(secondCall),
                new PlatformNotificationPreferenceRepository(secondCall),
                new QuietHoursRepository(secondCall),
                new DigestPreferenceRepository(secondCall),
                new HiddenBannerRepository(secondCall),
                new CountdownPreferenceRepository(secondCall));
            // No exception on the redelivery — everything on the retired side is already gone.
            await handler.HandleAsync(command, CancellationToken.None);
        }

        await using var read = Db();
        Assert.False(await read.NotificationPreferences.AnyAsync(p => p.RecipientId == $"actor:{retiredActorId}"));
        Assert.False(await read.PlatformNotificationPreferences.AnyAsync(p => p.ActorId == retiredActorId));
        Assert.Null(await read.QuietHours.FirstOrDefaultAsync(q => q.ActorId == retiredActorId));
        Assert.Null(await read.CountdownPreferences.FirstOrDefaultAsync(p => p.ActorId == retiredActorId));
        Assert.Null(await read.DigestPreferences.FirstOrDefaultAsync(p => p.ActorId == retiredActorId));
    }
}
