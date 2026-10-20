using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7349 — the timer that closes an item whose deadline passed. Run as the real hosted service on the real handler and
// repository (InMemory provider), because the thing worth checking is that a tick reaches the handler through a fresh scope
// and records a heartbeat, which a call to the handler alone would not show.
public sealed class ActionItemExpiryWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    private static async Task<(ServiceProvider Services, IHostedService Worker)> StartAsync(string database, Action<NotificationsDbContext> seed)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<TimeProvider>(new FixedTime(Now))
            .AddDbContext<NotificationsDbContext>(o => o.UseInMemoryDatabase(database))
            .AddScoped<IActionItemRepository, ActionItemRepository>()
            .AddScoped<ExpireDueActionItemsHandler>()
            .AddHeartbeatWorker<ActionItemExpiryWorker>("test-action-item-expiry", TimeSpan.FromMilliseconds(50))
            .BuildServiceProvider();

        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
            seed(db);
            await db.SaveChangesAsync();
        }

        var worker = services.GetServices<IHostedService>().OfType<ActionItemExpiryWorker>().Single();
        await worker.StartAsync(CancellationToken.None);
        return (services, worker);
    }

    private static ActionItem Item(DateTimeOffset? deadline) =>
        ActionItem.Create(
            null, RecipientRef.ForActor(Guid.NewGuid()), ActionItemType.TakeSeat, ActionItemSubjectKind.Slot, Guid.NewGuid(),
            visibleFromUtc: Now.AddDays(-1), now: Now.AddDays(-1), deadlineUtc: deadline);

    private static async Task<bool> WaitForAsync(Func<Task<bool>> condition)
    {
        // #8073 — generous on purpose: a pass returns at once, and a tick that is merely late on a loaded host is not the failure under test.
        var until = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < until)
        {
            if (await condition())
                return true;
            await Task.Delay(25);
        }

        return false;
    }

    [Fact]
    public async Task ATick_ExpiresTheItemsPastTheirDeadline_AndLeavesTheRest_AndReportsAHeartbeat()
    {
        var database = Guid.NewGuid().ToString();
        var due = Item(Now.AddHours(-1));
        var notYet = Item(Now.AddHours(1));
        var none = Item(null);
        var (services, worker) = await StartAsync(database, db => db.ActionItems.AddRange(due, notYet, none));

        try
        {
            var expired = await WaitForAsync(async () =>
            {
                await using var scope = services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
                return (await db.ActionItems.AsNoTracking().SingleAsync(i => i.Id == due.Id)).Status == ActionItemStatus.Expired;
            });

            Assert.True(expired);

            await using var check = services.CreateAsyncScope();
            var rows = await check.ServiceProvider.GetRequiredService<NotificationsDbContext>().ActionItems.AsNoTracking().ToListAsync();
            Assert.True(rows.Single(i => i.Id == notYet.Id).IsOpen);
            Assert.True(rows.Single(i => i.Id == none.Id).IsOpen);

            // #8073 — the heartbeat is stamped by PeriodicWorker AFTER the tick returns, while the item is already Expired once the
            // handler's SaveChanges lands: reading it right after the item check races the worker's own bookkeeping, and a loaded host
            // widens the gap. Wait for it like the item.
            var registry = services.GetRequiredService<IWorkerHeartbeatRegistry>();
            var ticked = await WaitForAsync(() => Task.FromResult(registry.Get("test-action-item-expiry") is { TotalTicks: > 0 }));
            Assert.True(ticked);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
            await services.DisposeAsync();
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
