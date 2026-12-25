// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// AUD-NOTI-013 / #8689 — what the idempotent attempt key does and does not cover, measured on a real server. The key set lives in the loaded
// instance and is not stored, and the row has no concurrency token: the guarantee is that ONE dispatcher per channel serialises the attempts
// on a row (each channel has one worker in the one web container), not a constraint of the database. A second load that happens after the
// first save sees a closed row and is refused by the state itself; only two loads BEFORE either save both go through. If a token is ever
// added (ADR-0029), the second test is the one that turns red, and AUD-NOTI-020's digest key `{Id}:digest` must change in the same change.
[Trait("Category", "RequiresContainer")]
[Collection(NotificationsPostgresCollection.Name)]
public sealed class NotificationAttemptSerialisationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset At = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"notification_attempts_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new NotificationsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<NotificationsDbContext> Options() =>
        new DbContextOptionsBuilder<NotificationsDbContext>().UseNpgsql(_connectionString).Options;

    private async Task<NotificationId> APendingRowAsync()
    {
        var request = NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Telegram, "booking.confirmation", "client:1",
            $"booking:{Guid.NewGuid()}:telegram", channelConfigured: true, duplicateRequest: false);
        await using var ctx = new NotificationsDbContext(Options());
        ctx.Notifications.Add(request);
        await ctx.SaveChangesAsync();
        return request.Id;
    }

    [Fact]
    public async Task AttemptsOneAfterTheOther_ARepeatedKeyAndAClosedRowAreBothRefused()
    {
        var id = await APendingRowAsync();

        await using (var first = new NotificationsDbContext(Options()))
        {
            var row = await first.Notifications.SingleAsync(n => n.Id == id);
            Assert.True(row.MarkSent("attempt-1", "msg-1", At));
            await first.SaveChangesAsync();
        }

        await using var second = new NotificationsDbContext(Options());
        var reloaded = await second.Notifications.SingleAsync(n => n.Id == id);
        Assert.False(reloaded.MarkSent("attempt-1", "msg-1", At));
        Assert.False(reloaded.MarkSent("attempt-2", "msg-2", At));
        Assert.Equal("msg-1", reloaded.ProviderMessageId);
    }

    [Fact]
    public async Task TwoLoadsBeforeEitherSave_BothSucceed_BecauseTheRowHasNoToken()
    {
        var id = await APendingRowAsync();
        await using var a = new NotificationsDbContext(Options());
        await using var b = new NotificationsDbContext(Options());
        var rowA = await a.Notifications.SingleAsync(n => n.Id == id);
        var rowB = await b.Notifications.SingleAsync(n => n.Id == id);
        Assert.True(rowA.MarkSent("attempt-1", "msg-a", At));
        Assert.True(rowB.MarkSent("attempt-1", "msg-b", At));

        await a.SaveChangesAsync();
        await b.SaveChangesAsync();

        await using var check = new NotificationsDbContext(Options());
        Assert.Equal("msg-b", (await check.Notifications.SingleAsync(n => n.Id == id)).ProviderMessageId);
    }
}
