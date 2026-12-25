// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// DEC-366 / the studio-less notifications chain, slice (d) — the REAL handler over the REAL repositories on a real PostgreSQL: a request with no
// studio is created for a person, refused for a client, deduplicated by the repository and by the key, and never returned by a studio-scoped reader.
// The tenanted request beside each is the control, so a zero is the missing studio and not a reader that returns nothing.
[Trait("Category", "RequiresContainer")]
[Collection(NotificationsPostgresCollection.Name)]
public sealed class NotificationRequestStudioLessHandlerTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly string Teacher = $"actor:{Guid.Parse("11111111-1111-1111-1111-111111111111")}";
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"notification_studio_less_handler_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new NotificationsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<NotificationsDbContext> Options() =>
        new DbContextOptionsBuilder<NotificationsDbContext>().UseNpgsql(_connectionString).Options;

    private static RequestNotificationHandler HandlerOver(NotificationsDbContext db) => new(
        new NotificationRepository(db),
        new NotificationPreferenceRepository(db),
        new PlatformNotificationPreferenceRepository(db),
        new QuietHoursRepository(db),
        new DigestPreferenceRepository(db),
        new TenantNotificationDefaultsRepository(db),
        TimeProvider.System);

    private async Task RequestAsync(TenantId? tenant, string recipient, string correlation, NotificationChannel channel = NotificationChannel.Telegram)
    {
        await using var db = new NotificationsDbContext(Options());
        await HandlerOver(db).HandleAsync(
            new RequestNotificationCommand(tenant, channel, "attendance.class.closed", recipient, correlation), CancellationToken.None);
    }

    [Fact]
    public async Task ARequestWithNoStudio_ForAPerson_IsStoredWithNoTenant()
    {
        await RequestAsync(tenant: null, Teacher, "occ-1");

        await using var read = new NotificationsDbContext(Options());
        var stored = await read.Notifications.AsNoTracking().SingleAsync();
        Assert.Null(stored.TenantIdOrNull);
        Assert.Equal(Teacher, stored.RecipientRef);
    }

    [Fact]
    public async Task ARequestWithNoStudio_ForAClient_IsRefusedWithTheTypedError_AndNothingIsStored()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RequestAsync(tenant: null, $"client:{Guid.NewGuid()}", "occ-1"));

        Assert.Equal(DomainErrorCodes.Notification.StudioLessRequiresActorRecipient, ex.Message);
        await using var read = new NotificationsDbContext(Options());
        Assert.Equal(0, await read.Notifications.CountAsync());
    }

    [Fact]
    public async Task TheSameStudioLessRequestTwice_IsADuplicate_ButTheSameKeyUnderAStudioIsNot()
    {
        await RequestAsync(tenant: null, Teacher, "occ-1");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(tenant: null, Teacher, "occ-1"));
        Assert.Equal(DomainErrorCodes.Notification.DuplicateRequest, ex.Message);

        await RequestAsync(TenantId.New(), Teacher, "occ-1");
        await using var read = new NotificationsDbContext(Options());
        Assert.Equal(2, await read.Notifications.CountAsync());
    }

    // The in-app channel deduplicates by a key that ignores status; with no tenant it must hold too (NULLS NOT DISTINCT).
    [Fact]
    public async Task TheSameStudioLessInAppRequestTwice_IsADuplicate()
    {
        await RequestAsync(tenant: null, Teacher, "occ-2", NotificationChannel.InApp);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RequestAsync(tenant: null, Teacher, "occ-2", NotificationChannel.InApp));

        Assert.Equal(DomainErrorCodes.Notification.DuplicateRequest, ex.Message);
    }

    [Fact]
    public async Task AStudioScopedReader_NeverReturnsAStudioLessRequest_ButTheRecipientsReaderDoes()
    {
        var studio = TenantId.New();
        await RequestAsync(studio, Teacher, "occ-tenanted");
        await RequestAsync(tenant: null, Teacher, "occ-studio-less");

        await using var read = new NotificationsDbContext(Options());
        var repository = new NotificationRepository(read);

        var pending = await repository.GetPendingAsync(studio, CancellationToken.None);
        Assert.Equal("occ-tenanted", Assert.Single(pending).CorrelationKey);
        Assert.Equal(1, await repository.GetUnreadCountAsync(studio, CancellationToken.None));

        var byRecipient = await repository.GetByRecipientRefsAsync([Teacher], CancellationToken.None);
        Assert.Equal(2, byRecipient.Count);
        Assert.Contains(byRecipient, n => n.TenantIdOrNull is null);

        var unread = await new NotificationRepository(read).GetUnreadByRecipientRefsAsync([Teacher], ["attendance.class.closed"], CancellationToken.None);
        Assert.Contains(unread, u => u.TenantId is null);
        Assert.Contains(unread, u => u.TenantId == studio.Value);
    }
}
