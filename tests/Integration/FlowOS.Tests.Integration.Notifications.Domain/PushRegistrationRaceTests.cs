// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// AUD-NOTI-012 / #8689 — two tabs register the SAME endpoint at once. Both see no row, both insert, and the loser meets
// ix_push_subscriptions_endpoint: it must find the winner and refresh it, not surface a raw DbUpdateException (a 500). The owner-change
// branch (the device is now another person's) removes and adds one endpoint in a single SaveChanges: its ordering is measured here too.
// Real PostgreSQL on purpose — an in-memory provider has no unique index to lose to.
[Trait("Category", "RequiresContainer")]
[Collection(NotificationsPostgresCollection.Name)]
public sealed class PushRegistrationRaceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"push_registration_race_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new NotificationsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<NotificationsDbContext> Options() =>
        new DbContextOptionsBuilder<NotificationsDbContext>().UseNpgsql(_connectionString).Options;

    private static string NewEndpoint() => $"https://push.example.com/send/{Guid.NewGuid():N}";

    private async Task<Exception?> SubscribeAsync(PlatformActorId actor, string endpoint, string keys)
    {
        await using var ctx = new NotificationsDbContext(Options());
        var handler = new SubscribePushHandler(new PushSubscriptionRepository(ctx), TimeProvider.System);
        try
        {
            await handler.HandleAsync(new SubscribePushCommand(actor, endpoint, keys, keys, "Chrome"), CancellationToken.None);
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private async Task<List<(Guid Actor, string P256dh)>> RowsAsync(string endpoint)
    {
        await using var ctx = new NotificationsDbContext(Options());
        var rows = await ctx.PushSubscriptions.Where(s => s.Endpoint == endpoint).ToListAsync();
        return rows.Select(s => (s.ActorId.Value, s.P256dh)).ToList();
    }

    [Fact]
    public async Task TwoTabsRegisteringTheSameEndpoint_LeaveOneRow_AndNeitherThrows()
    {
        var actor = PlatformActorId.New();
        var endpoint = NewEndpoint();

        var outcomes = await Task.WhenAll(SubscribeAsync(actor, endpoint, "keys-a"), SubscribeAsync(actor, endpoint, "keys-b"));

        Assert.All(outcomes, o => Assert.Null(o));
        var row = Assert.Single(await RowsAsync(endpoint));
        Assert.Equal(actor.Value, row.Actor);
    }

    [Fact]
    public async Task TwoPeopleRegisteringTheSameDeviceAtOnce_LeaveOneRow_AndNeitherThrows()
    {
        var endpoint = NewEndpoint();

        var outcomes = await Task.WhenAll(
            SubscribeAsync(PlatformActorId.New(), endpoint, "keys-a"), SubscribeAsync(PlatformActorId.New(), endpoint, "keys-b"));

        Assert.All(outcomes, o => Assert.Null(o));
        Assert.Single(await RowsAsync(endpoint));
    }

    [Fact]
    public async Task ADeviceThatChangedOwner_IsMovedInOneSave()
    {
        var endpoint = NewEndpoint();
        var first = PlatformActorId.New();
        var second = PlatformActorId.New();
        Assert.Null(await SubscribeAsync(first, endpoint, "keys-a"));

        Assert.Null(await SubscribeAsync(second, endpoint, "keys-b"));

        var row = Assert.Single(await RowsAsync(endpoint));
        Assert.Equal(second.Value, row.Actor);
        Assert.Equal("keys-b", row.P256dh);
    }
}
