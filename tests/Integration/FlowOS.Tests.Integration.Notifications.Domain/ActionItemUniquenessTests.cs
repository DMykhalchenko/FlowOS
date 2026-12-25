// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// D24-Q15 (2) — a redelivered event gives ONE row, also when the item has no tenant. A unique index treats NULLs
// as distinct, so the studio-less case is the one an in-memory provider would pass and PostgreSQL would not:
// this runs against a real server on purpose, and the first test proves it can answer «no» by creating the
// duplicate on a column that is NOT NULL.
[Trait("Category", "RequiresContainer")]
[Collection(NotificationsPostgresCollection.Name)]
public sealed class ActionItemUniquenessTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);
    private static readonly RecipientRef Teacher = RecipientRef.ForActor(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly Guid Occurrence = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"action_items_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new NotificationsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<NotificationsDbContext> Options() =>
        new DbContextOptionsBuilder<NotificationsDbContext>().UseNpgsql(_connectionString).Options;

    private static ActionItem MarkAttendance(TenantId? tenant, ActionItemRecipient recipient) =>
        ActionItem.Create(
            tenant, recipient, ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Occurrence,
            visibleFromUtc: Now, now: Now);

    private async Task<bool> AddAsync(ActionItem item)
    {
        await using var ctx = new NotificationsDbContext(Options());
        return await new ActionItemRepository(ctx).TryAddAsync(item, CancellationToken.None);
    }

    private async Task<int> CountAsync()
    {
        await using var ctx = new NotificationsDbContext(Options());
        return await ctx.ActionItems.CountAsync();
    }

    [Fact]
    public async Task RedeliveryWithATenant_GivesOneRow()
    {
        var tenant = TenantId.New();

        Assert.True(await AddAsync(MarkAttendance(tenant, Teacher)));
        Assert.False(await AddAsync(MarkAttendance(tenant, Teacher)));

        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task RedeliveryWithoutATenant_GivesOneRow()
    {
        Assert.True(await AddAsync(MarkAttendance(null, Teacher)));
        Assert.False(await AddAsync(MarkAttendance(null, Teacher)));

        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task TheIndexIsTheOnlyThingThatRefusesTheNullTenantDuplicate()
    {
        await using (var ctx = new NotificationsDbContext(Options()))
        {
            await ctx.Database.ExecuteSqlRawAsync(
                "DROP INDEX notifications.ux_action_items_recipient_type_subject");
            await ctx.Database.ExecuteSqlRawAsync(
                "CREATE UNIQUE INDEX ux_action_items_recipient_type_subject ON notifications.action_items " +
                "(tenant_id, recipient_ref, type, subject_kind, subject_id)");
        }

        Assert.True(await AddAsync(MarkAttendance(null, Teacher)));
        Assert.True(await AddAsync(MarkAttendance(null, Teacher)));

        Assert.Equal(2, await CountAsync());
    }

    // #12322 — through the handler on a real server: the replaced row leaves the unique index free, and the time read back
    // (cut to microseconds) still matches a redelivery of the event that made it.
    [Fact]
    public async Task ALaterRefundObligation_ReplacesTheReturnedItem_AndItsRedeliveryChangesNothing()
    {
        var tenant = TenantId.New();
        var payment = Guid.NewGuid();
        var later = Now.AddDays(1).AddTicks(7);
        CreateActionItemCommand Refund(DateTimeOffset owedAt) => new(
            tenant, ActionItemRecipient.ForSpace(tenant), ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, payment,
            owedAt, null, null, owedAt);
        async Task<bool> CreateAsync(DateTimeOffset owedAt)
        {
            await using var ctx = new NotificationsDbContext(Options());
            return await new CreateActionItemHandler(new ActionItemRepository(ctx)).HandleAsync(Refund(owedAt), CancellationToken.None);
        }

        async Task ReturnedAsync()
        {
            await using var ctx = new NotificationsDbContext(Options());
            await new ResolveActionItemsHandler(new ActionItemRepository(ctx)).HandleAsync(
                new ResolveActionItemsCommand(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, payment, Now.AddMinutes(5)),
                CancellationToken.None);
        }

        Assert.True(await CreateAsync(Now));
        await ReturnedAsync();
        Assert.True(await CreateAsync(later));
        await ReturnedAsync();
        Assert.False(await CreateAsync(later));

        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task ASpaceItem_IsOneRowForTheSpace_HoweverManyTimesItIsDelivered()
    {
        var tenant = TenantId.New();

        Assert.True(await AddAsync(MarkAttendance(tenant, ActionItemRecipient.ForSpace(tenant))));
        Assert.False(await AddAsync(MarkAttendance(tenant, ActionItemRecipient.ForSpace(tenant))));

        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task ThePersonalItemAndTheSpaceItem_OfTheSameSubject_AreTwoItems()
    {
        var tenant = TenantId.New();

        Assert.True(await AddAsync(MarkAttendance(tenant, Teacher)));
        Assert.True(await AddAsync(MarkAttendance(tenant, ActionItemRecipient.ForSpace(tenant))));

        Assert.Equal(2, await CountAsync());
    }

    [Fact]
    public async Task TheSameRecipientAndSubject_InTwoTenants_AreTwoItems()
    {
        Assert.True(await AddAsync(MarkAttendance(TenantId.New(), Teacher)));
        Assert.True(await AddAsync(MarkAttendance(TenantId.New(), Teacher)));

        Assert.Equal(2, await CountAsync());
    }

    [Fact]
    public async Task FindAsync_MatchesANullTenantKey()
    {
        await AddAsync(MarkAttendance(null, Teacher));

        await using var ctx = new NotificationsDbContext(Options());
        var found = await new ActionItemRepository(ctx).FindAsync(
            null, Teacher.ToString(), ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Occurrence,
            CancellationToken.None);

        Assert.NotNull(found);
        Assert.Null(found.TenantId);
    }
}
