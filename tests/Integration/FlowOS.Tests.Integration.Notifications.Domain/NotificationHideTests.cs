// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// #7336 (D15-W6) — «Сховати»: the REAL hide handler over the REAL repository on a real PostgreSQL. Hiding is recipient-scoped, idempotent, takes the row out of the
// recipient's inbox read, and never deletes the record. The second recipient's notification beside it is the control: it stays visible, so an untouched row
// is the scoping and not a reader that returns nothing.
[Trait("Category", "RequiresContainer")]
[Collection(NotificationsPostgresCollection.Name)]
public sealed class NotificationHideTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly string Olena = $"actor:{Guid.Parse("11111111-1111-1111-1111-111111111111")}";
    private static readonly string Maria = $"actor:{Guid.Parse("22222222-2222-2222-2222-222222222222")}";
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset HiddenAt = new(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"notification_hide_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new NotificationsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<NotificationsDbContext> Options() =>
        new DbContextOptionsBuilder<NotificationsDbContext>().UseNpgsql(_connectionString).Options;

    private static RequestNotificationHandler RequestOver(NotificationsDbContext db) => new(
        new NotificationRepository(db),
        new NotificationPreferenceRepository(db),
        new PlatformNotificationPreferenceRepository(db),
        new QuietHoursRepository(db),
        new DigestPreferenceRepository(db),
        new TenantNotificationDefaultsRepository(db),
        TimeProvider.System);

    private async Task<NotificationId> RequestAsync(string recipient, string correlation)
    {
        await using (var db = new NotificationsDbContext(Options()))
        {
            await RequestOver(db).HandleAsync(
                new RequestNotificationCommand(Studio, NotificationChannel.InApp, "booking.confirmed", recipient, correlation), CancellationToken.None);
        }

        await using var read = new NotificationsDbContext(Options());
        var stored = await read.Notifications.AsNoTracking().SingleAsync(n => n.RecipientRef == recipient && n.CorrelationKey == correlation);
        return stored.Id;
    }

    private async Task<bool> HideAsync(NotificationId id, string recipient)
    {
        await using var db = new NotificationsDbContext(Options());
        return await new HideNotificationByRecipientHandler(new NotificationRepository(db))
            .HandleAsync(new HideNotificationByRecipientCommand(id, [recipient], HiddenAt), CancellationToken.None);
    }

    private async Task<int> InboxCountAsync(string recipient)
    {
        await using var db = new NotificationsDbContext(Options());
        return (await new NotificationRepository(db).GetByRecipientRefsAsync([recipient], CancellationToken.None)).Count;
    }

    [Fact]
    public async Task HidingOwnNotification_TakesItOutOfTheInbox_ButKeepsTheRecord()
    {
        var id = await RequestAsync(Olena, "b-1");
        Assert.Equal(1, await InboxCountAsync(Olena));

        Assert.True(await HideAsync(id, Olena));

        Assert.Equal(0, await InboxCountAsync(Olena));
        await using var read = new NotificationsDbContext(Options());
        var kept = await read.Notifications.AsNoTracking().SingleAsync(n => n.Id == id);
        Assert.NotNull(kept.HiddenAtUtc);
        Assert.Equal("booking.confirmed", kept.TemplateKey);
    }

    [Fact]
    public async Task HidingTwice_IsIdempotent_TheSecondCallHidesNothing()
    {
        var id = await RequestAsync(Olena, "b-1");

        Assert.True(await HideAsync(id, Olena));
        Assert.False(await HideAsync(id, Olena));
    }

    [Fact]
    public async Task HidingSomeoneElsesNotification_TouchesNothing_AndTheirInboxIsUnchanged()
    {
        var marias = await RequestAsync(Maria, "b-2");
        var olenas = await RequestAsync(Olena, "b-1");

        Assert.False(await HideAsync(marias, Olena));

        Assert.Equal(1, await InboxCountAsync(Maria));
        Assert.Equal(1, await InboxCountAsync(Olena));
        Assert.True(await HideAsync(olenas, Olena));
        Assert.Equal(1, await InboxCountAsync(Maria));
    }
}
