// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// DEC-366 / the studio-less notifications chain, slice (a)+(b) — a NotificationRequest may have no tenant, and the two unique indexes that
// deduplicate it must still hold for one. A unique index treats NULLs as distinct, so a studio-less duplicate is the case an in-memory
// provider would pass and PostgreSQL would not: this runs on a real server on purpose, and the control proves it can answer «no» by letting the
// duplicate in once the indexes lose their NULLS NOT DISTINCT clause. Nothing creates a null-tenant request yet (Create still takes a TenantId),
// so the studio-less row is made the one way it can exist today: a normal request whose tenant column is then set to NULL.
[Trait("Category", "RequiresContainer")]
[Collection(NotificationsPostgresCollection.Name)]
public sealed class NotificationRequestStudioLessTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string PendingIndex = "ux_notification_requests_pending_correlation";
    private const string InAppIndex = "ux_notification_requests_inapp_correlation";
    private const string MigrationBefore = "20261016155242_AddActionItems";
    private const string Recipient = "actor:11111111-1111-1111-1111-111111111111";
    private const string Correlation = "occurrence-22222222";
    private const string Template = "attendance.class.closed";
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"notification_studio_less_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new NotificationsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<NotificationsDbContext> Options() =>
        new DbContextOptionsBuilder<NotificationsDbContext>().UseNpgsql(_connectionString).Options;

    // Two requests of the same key under two DIFFERENT tenants — allowed — so the test can drop the tenant of either.
    private async Task<(NotificationId First, NotificationId Second)> TwoRequestsOfOneKeyAsync(NotificationChannel channel)
    {
        await using var ctx = new NotificationsDbContext(Options());
        var first = NotificationRequest.Create(TenantId.New(), channel, Template, Recipient, Correlation, channelConfigured: true, duplicateRequest: false);
        var second = NotificationRequest.Create(TenantId.New(), channel, Template, Recipient, Correlation, channelConfigured: true, duplicateRequest: false);
        ctx.Notifications.AddRange(first, second);
        await ctx.SaveChangesAsync();
        return (first.Id, second.Id);
    }

    private async Task DropTheTenantOfAsync(NotificationId id)
    {
        await using var ctx = new NotificationsDbContext(Options());
        await ctx.Database.ExecuteSqlRawAsync("UPDATE notifications.notification_requests SET tenant_id = NULL WHERE id = {0}", id.Value);
    }

    // The in-app index has no status filter, but the pending index also covers an in-app row while it is Requested. Marking the rows Sent (as a
    // displayed in-app record is, #3679) takes them out of the pending index so the in-app one is the only thing that can refuse the duplicate.
    private async Task MarkSentAsync(params NotificationId[] ids)
    {
        await using var ctx = new NotificationsDbContext(Options());
        foreach (var id in ids)
            await ctx.Database.ExecuteSqlRawAsync(
                "UPDATE notifications.notification_requests SET status = {0} WHERE id = {1}", (int)NotificationDeliveryStatus.Sent, id.Value);
    }

    [Fact]
    public async Task ARequestWithNoTenant_IsReadAsNullTenant_AndTheTenantViewThrowsInsteadOfAnswering()
    {
        var (first, _) = await TwoRequestsOfOneKeyAsync(NotificationChannel.Email);
        await DropTheTenantOfAsync(first);

        await using var ctx = new NotificationsDbContext(Options());
        var stored = await ctx.Notifications.AsNoTracking().SingleAsync(n => n.Id == first);

        Assert.Null(stored.TenantIdOrNull);
        Assert.Null(((INullableTenantOwned)stored).TenantId);
        var ex = Assert.Throws<InvalidOperationException>(() => stored.TenantId);
        Assert.Equal("notification.tenant_id_not_applicable_for_studioless_request", ex.Message);
    }

    [Fact]
    public async Task ASecondStudioLessPendingRequestOfTheSameKey_IsRefusedByThePendingIndex()
    {
        var (first, second) = await TwoRequestsOfOneKeyAsync(NotificationChannel.Email);
        await DropTheTenantOfAsync(first);

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => DropTheTenantOfAsync(second));

        Assert.Contains(PendingIndex, ex.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASecondStudioLessInAppRequestOfTheSameKey_IsRefusedByTheInAppIndex_EvenOnceSent()
    {
        var (first, second) = await TwoRequestsOfOneKeyAsync(NotificationChannel.InApp);
        await MarkSentAsync(first, second);
        await DropTheTenantOfAsync(first);

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => DropTheTenantOfAsync(second));

        Assert.Contains(InAppIndex, ex.ToString(), StringComparison.Ordinal);
    }

    // The control, and the reason the two tests above prove something: without the clause the same two studio-less rows coexist.
    [Fact]
    public async Task TheClauseIsTheOnlyThingThatRefusesTheStudioLessDuplicate()
    {
        await using (var ctx = new NotificationsDbContext(Options()))
        {
            await ctx.Database.ExecuteSqlRawAsync($"DROP INDEX notifications.{PendingIndex}");
            await ctx.Database.ExecuteSqlRawAsync(
                $"CREATE UNIQUE INDEX {PendingIndex} ON notifications.notification_requests " +
                "(tenant_id, recipient_ref, correlation_key, channel, template_key) WHERE status = 1");
        }

        var (first, second) = await TwoRequestsOfOneKeyAsync(NotificationChannel.Email);
        await DropTheTenantOfAsync(first);
        await DropTheTenantOfAsync(second);

        await using var read = new NotificationsDbContext(Options());
        Assert.Equal(2, await read.Notifications.CountAsync(n => n.TenantIdOrNull == null));
    }

    [Fact]
    public async Task TwoRequestsOfTheSameKeyUnderDifferentTenants_StillCoexist()
    {
        var (first, second) = await TwoRequestsOfOneKeyAsync(NotificationChannel.Email);

        await using var ctx = new NotificationsDbContext(Options());
        Assert.Equal(2, await ctx.Notifications.CountAsync(n => n.Id == first || n.Id == second));
    }

    // DEC-366 — the platform board groups failures per STUDIO. A failed request with no studio is its recipient's, not a studio's, so it stays off
    // the board and does not break it; the control is the same failure under a tenant, which is on the board.
    [Fact]
    public async Task TheFailureBoard_LeavesAStudioLessFailureOut_AndKeepsTheTenantedOneOnIt()
    {
        var failedAt = new DateTimeOffset(2026, 10, 18, 9, 0, 0, TimeSpan.Zero);
        var tenant = TenantId.New();
        NotificationId tenanted;
        NotificationId studioLess;
        await using (var ctx = new NotificationsDbContext(Options()))
        {
            var a = NotificationRequest.Create(tenant, NotificationChannel.Email, Template, Recipient, "occ-a", channelConfigured: true, duplicateRequest: false);
            var b = NotificationRequest.Create(TenantId.New(), NotificationChannel.Email, Template, Recipient, "occ-b", channelConfigured: true, duplicateRequest: false);
            a.MarkFailed("attempt-a", "smtp_refused", failedAt, willRetry: false);
            b.MarkFailed("attempt-b", "smtp_refused", failedAt, willRetry: false);
            ctx.Notifications.AddRange(a, b);
            await ctx.SaveChangesAsync();
            tenanted = a.Id;
            studioLess = b.Id;
        }

        await DropTheTenantOfAsync(studioLess);

        await using var read = new NotificationsDbContext(Options());
        var groups = await new FlowOS.Modules.Notifications.Infrastructure.PlatformAdmin.PlatformAdminNotificationRepository(read)
            .ListFailureGroupsAsync(failedAt.AddHours(-1), failedAt.AddHours(1), CancellationToken.None);

        var group = Assert.Single(groups);
        Assert.Equal(tenant.Value, group.TenantId);
        _ = tenanted;
    }

    // The migration cannot be rolled back over a studio-less row: a zero-Guid tenant would file it under a tenant that does not exist. The control is the
    // same rollback with no such row, which must go through — a refusal that fired for every database would pass for the wrong reason.
    [Fact]
    public async Task RollingBackTheNullableTenant_IsRefusedOnlyWhileAStudioLessRowExists()
    {
        var (first, _) = await TwoRequestsOfOneKeyAsync(NotificationChannel.Email);
        await DropTheTenantOfAsync(first);

        await using (var ctx = new NotificationsDbContext(Options()))
        {
            var ex = await Assert.ThrowsAnyAsync<Exception>(() => ctx.GetService<IMigrator>().MigrateAsync(MigrationBefore));
            Assert.Contains("studio-less rows", ex.ToString(), StringComparison.Ordinal);
        }

        await using (var ctx = new NotificationsDbContext(Options()))
            await ctx.Database.ExecuteSqlRawAsync("DELETE FROM notifications.notification_requests WHERE tenant_id IS NULL");

        await using (var ctx = new NotificationsDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(MigrationBefore);
    }
}
