// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #8685 - against a real Postgres: the subject key is read out of a jsonb column EF cannot look inside, and the retention delete is a
// single statement per batch.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class NotificationRetentionAndSubjectScrubTests : IClassFixture<OutboxFixture>
{
    // NotificationRequest.Create stamps the row with the wall clock, so the sweep's «now» must be later than the rows seeded here: a day
    // past the real clock is enough, and the test never depends on how old the seeded rows are beyond that.
    private static readonly TimeProvider Clock = TimeProvider.System;

    private readonly OutboxFixture _db;

    public NotificationRetentionAndSubjectScrubTests(OutboxFixture db) => _db = db;

    private NotificationsDbContext Db() => new(new DbContextOptionsBuilder<NotificationsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static NotificationRequest About(TenantId tenant, Guid? client, string correlation) =>
        NotificationRequest.Create(
            tenant, NotificationChannel.Email, "booking.host_notified", $"actor:{Guid.NewGuid()}", correlation, true, false,
            parameters: client is null
                ? ImmutableDictionary<string, string>.Empty.Add("Name", "Хтось")
                : ImmutableDictionary<string, string>.Empty
                    .Add("Name", "Олена Коваль").Add("Note", "алергія").Add("ClassName", "Йога")
                    .Add(NotificationParameterKeys.SubjectClientId, client.Value.ToString()));

    [Fact]
    public async Task Scrub_FindsRowsOfThisTenantAboutThisClient_AndNoOthers()
    {
        var tenant = TenantId.New();
        var otherTenant = TenantId.New();
        var client = Guid.NewGuid();
        var correlation = $"c-{Guid.NewGuid()}";
        var mine = About(tenant, client, correlation);
        var otherClient = About(tenant, Guid.NewGuid(), correlation + "-2");
        var otherTenantsRow = About(otherTenant, client, correlation + "-3");
        var noSubject = About(tenant, null, correlation + "-4");

        await using (var seed = Db())
        {
            seed.Notifications.AddRange(mine, otherClient, otherTenantsRow, noSubject);
            await seed.SaveChangesAsync();
        }

        await using (var write = Db())
            await new ScrubClientSubjectNotificationsHandler(new NotificationErasureStore(write))
                .HandleAsync(new ScrubClientSubjectNotificationsCommand(tenant, client), CancellationToken.None);

        await using var read = Db();
        var scrubbed = await read.Notifications.SingleAsync(n => n.Id == mine.Id);
        Assert.Equal("—", scrubbed.Parameters["Name"]);
        Assert.Equal("Йога", scrubbed.Parameters["ClassName"]);
        Assert.DoesNotContain("Note", scrubbed.Parameters.Keys);
        Assert.DoesNotContain(NotificationParameterKeys.SubjectClientId, scrubbed.Parameters.Keys);
        Assert.Equal("Олена Коваль", (await read.Notifications.SingleAsync(n => n.Id == otherClient.Id)).Parameters["Name"]);
        Assert.Equal("Олена Коваль", (await read.Notifications.SingleAsync(n => n.Id == otherTenantsRow.Id)).Parameters["Name"]);
        Assert.Equal("Хтось", (await read.Notifications.SingleAsync(n => n.Id == noSubject.Id)).Parameters["Name"]);
    }

    [Fact]
    public async Task Scrub_CalledTwice_SecondCallIsANoOp()
    {
        var tenant = TenantId.New();
        var client = Guid.NewGuid();
        var row = About(tenant, client, $"c-{Guid.NewGuid()}");

        await using (var seed = Db())
        {
            seed.Notifications.Add(row);
            await seed.SaveChangesAsync();
        }

        for (var i = 0; i < 2; i++)
            await using (var write = Db())
                await new ScrubClientSubjectNotificationsHandler(new NotificationErasureStore(write))
                    .HandleAsync(new ScrubClientSubjectNotificationsCommand(tenant, client), CancellationToken.None);

        await using var read = Db();
        Assert.Equal("—", (await read.Notifications.SingleAsync(n => n.Id == row.Id)).Parameters["Name"]);
    }

    [Fact]
    public async Task Purge_DeletesRowsRequestedBeforeTheCutoff_AndKeepsTheRecentOnes()
    {
        var tenant = TenantId.New();
        var old = About(tenant, null, $"old-{Guid.NewGuid()}");
        var recent = About(tenant, null, $"recent-{Guid.NewGuid()}");
        var now = Clock.GetUtcNow();
        var cutoff = now.AddMonths(-12);

        await using (var seed = Db())
        {
            seed.Notifications.AddRange(old, recent);
            await seed.SaveChangesAsync();
            await seed.Database.ExecuteSqlInterpolatedAsync(
                $"update notifications.notification_requests set requested_at_utc = {cutoff.AddDays(-1)} where id = {old.Id.Value}");
        }

        int deleted;
        await using (var write = Db())
            deleted = await new PurgeExpiredNotificationsHandler(new NotificationErasureStore(write))
                .HandleAsync(new PurgeExpiredNotificationsCommand(now), CancellationToken.None);

        await using var read = Db();
        Assert.True(deleted >= 1);
        Assert.False(await read.Notifications.AnyAsync(n => n.Id == old.Id));
        Assert.True(await read.Notifications.AnyAsync(n => n.Id == recent.Id));
    }
}
