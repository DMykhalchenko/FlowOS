// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// The queries of «Потребує дії» against a real PostgreSQL: the order is written in LINQ and translated to SQL, and the
// NULL handling of that order (an item with no deadline last) is exactly what a translation gets wrong silently.
[Trait("Category", "RequiresContainer")]
[Collection(NotificationsPostgresCollection.Name)]
public sealed class ActionItemRepositoryQueryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);
    private static readonly string Teacher = RecipientRef.ForActor(Guid.Parse("11111111-1111-1111-1111-111111111111")).ToString();
    private static readonly string Other = RecipientRef.ForActor(Guid.Parse("22222222-2222-2222-2222-222222222222")).ToString();
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"action_item_queries_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new NotificationsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<NotificationsDbContext> Options() =>
        new DbContextOptionsBuilder<NotificationsDbContext>().UseNpgsql(_connectionString).Options;

    private async Task<Guid> AddAsync(
        string recipient, DateTimeOffset? deadline = null, DateTimeOffset? classStart = null, DateTimeOffset? visibleFrom = null,
        ActionItemType type = ActionItemType.MarkAttendance)
    {
        var subject = Guid.NewGuid();
        var recipientRef = RecipientRef.TryParse(recipient, out var parsed) ? ActionItemRecipient.From(parsed) : throw new InvalidOperationException();
        await using var ctx = new NotificationsDbContext(Options());
        await new ActionItemRepository(ctx).TryAddAsync(
            ActionItem.Create(null, recipientRef, type, ActionItemSubjectKind.Occurrence, subject, visibleFrom ?? Now, Now, deadline, classStart),
            CancellationToken.None);
        return subject;
    }

    [Fact]
    public async Task OpenVisible_IsOrderedByDeadline_ThenClassStart_AndItemsWithNoneComeLast()
    {
        var none = await AddAsync(Teacher);
        var late = await AddAsync(Teacher, deadline: Now.AddDays(3));
        var lateClass = await AddAsync(Teacher, deadline: Now.AddDays(1), classStart: Now.AddHours(9));
        var soon = await AddAsync(Teacher, deadline: Now.AddHours(2));
        var earlyClass = await AddAsync(Teacher, deadline: Now.AddDays(1), classStart: Now.AddHours(8));

        await using var ctx = new NotificationsDbContext(Options());
        var items = await new ActionItemRepository(ctx).GetOpenVisibleAsync([Teacher], Now, CancellationToken.None);

        Assert.Equal([soon, earlyClass, lateClass, late, none], items.Select(i => i.SubjectId));
    }

    [Fact]
    public async Task OpenVisible_HidesWhatIsNotYetVisible_AndWhatBelongsToAnotherRecipient()
    {
        var visible = await AddAsync(Teacher);
        await AddAsync(Teacher, visibleFrom: Now.AddHours(1));
        await AddAsync(Other);

        await using var ctx = new NotificationsDbContext(Options());
        var items = await new ActionItemRepository(ctx).GetOpenVisibleAsync([Teacher], Now, CancellationToken.None);

        Assert.Equal(visible, Assert.Single(items).SubjectId);
    }

    // #11704 — the sweep's read: the rows of every space, of the asked types only, open or closed, visible yet or not; never a person's.
    [Fact]
    public async Task ForSpaces_ReadsEverySpacesRowsOfTheAskedTypes_OpenAndClosed()
    {
        var first = TenantId.New();
        var second = TenantId.New();
        var owed = await AddForSpaceAsync(first, ActionItemType.RefundOwed);
        var later = await AddForSpaceAsync(second, ActionItemType.OverSettled, visibleFrom: Now.AddDays(1));
        await AddForSpaceAsync(first, ActionItemType.MarkAttendance);
        var closed = await AddForSpaceAsync(second, ActionItemType.RefundOwed);
        await AddAsync(Teacher, type: ActionItemType.RefundOwed);
        await using (var closing = new NotificationsDbContext(Options()))
        {
            await new ResolveActionItemsHandler(new ActionItemRepository(closing)).HandleAsync(
                new ResolveActionItemsCommand(ActionItemType.RefundOwed, ActionItemSubjectKind.Occurrence, closed, Now), CancellationToken.None);
        }

        await using var ctx = new NotificationsDbContext(Options());
        var items = await new ActionItemRepository(ctx).GetForSpacesAsync([ActionItemType.RefundOwed, ActionItemType.OverSettled], CancellationToken.None);

        Assert.Equal(new[] { owed, later, closed }.Order(), items.Select(i => i.SubjectId).Order());
    }

    private async Task<Guid> AddForSpaceAsync(TenantId space, ActionItemType type, DateTimeOffset? visibleFrom = null)
    {
        var subject = Guid.NewGuid();
        await using var ctx = new NotificationsDbContext(Options());
        await new ActionItemRepository(ctx).TryAddAsync(
            ActionItem.Create(space, ActionItemRecipient.ForSpace(space), type, ActionItemSubjectKind.Occurrence, subject, visibleFrom ?? Now, Now, null, null),
            CancellationToken.None);
        return subject;
    }

    [Fact]
    public async Task OpenVisible_TakesSeveralRefsOfOnePerson()
    {
        var a = await AddAsync(Teacher);
        var b = await AddAsync(Other);

        await using var ctx = new NotificationsDbContext(Options());
        var items = await new ActionItemRepository(ctx).GetOpenVisibleAsync([Teacher, Other], Now, CancellationToken.None);

        Assert.Equal(new[] { a, b }.Order(), items.Select(i => i.SubjectId).Order());
    }

    [Fact]
    public async Task ResolvingBySubject_ClosesEveryRecipientsItem_AndTheyLeaveTheOpenList()
    {
        var subject = await AddAsync(Teacher);
        await using (var ctx = new NotificationsDbContext(Options()))
            await new ActionItemRepository(ctx).TryAddAsync(
                ActionItem.Create(null, RecipientRef.ForActor(Guid.Parse("22222222-2222-2222-2222-222222222222")), ActionItemType.MarkAttendance,
                    ActionItemSubjectKind.Occurrence, subject, Now, Now),
                CancellationToken.None);

        await using (var ctx = new NotificationsDbContext(Options()))
        {
            var repo = new ActionItemRepository(ctx);
            var open = await repo.GetOpenBySubjectAsync(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, subject, null, CancellationToken.None);
            Assert.Equal(2, open.Count);
            foreach (var item in open)
                item.Resolve(Now);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using var check = new NotificationsDbContext(Options());
        var repository = new ActionItemRepository(check);
        Assert.Empty(await repository.GetOpenVisibleAsync([Teacher, Other], Now, CancellationToken.None));
        Assert.Equal(2, (await repository.GetClosedAsync([Teacher, Other], 10, CancellationToken.None)).Count);
    }

    [Fact]
    public async Task DueForExpiry_ReturnsOnlyOpenItemsPastTheirDeadline_OldestFirst_AndHonoursTheBatch()
    {
        var earlier = Now.AddHours(-2);
        var older = await AddAsync(Teacher, deadline: Now.AddMinutes(-30), visibleFrom: earlier);
        var old = await AddAsync(Teacher, deadline: Now.AddMinutes(-10), visibleFrom: earlier);
        await AddAsync(Teacher, deadline: Now.AddMinutes(30));
        await AddAsync(Teacher);

        await using var ctx = new NotificationsDbContext(Options());
        var repo = new ActionItemRepository(ctx);

        Assert.Equal([older, old], (await repo.GetDueForExpiryAsync(Now, 10, CancellationToken.None)).Select(i => i.SubjectId));
        Assert.Equal([older], (await repo.GetDueForExpiryAsync(Now, 1, CancellationToken.None)).Select(i => i.SubjectId));
    }

    [Fact]
    public async Task ClosedItems_AreNewestClosingFirst_AndNeverIncludeAnOpenOne()
    {
        var first = await AddAsync(Teacher);
        var second = await AddAsync(Teacher);
        await AddAsync(Teacher);

        await using (var ctx = new NotificationsDbContext(Options()))
        {
            var repo = new ActionItemRepository(ctx);
            foreach (var (subject, at) in new[] { (first, Now), (second, Now.AddMinutes(5)) })
            {
                var item = (await repo.GetOpenBySubjectAsync(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, subject, null, CancellationToken.None)).Single();
                item.Resolve(at);
            }
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using var check = new NotificationsDbContext(Options());
        var closed = await new ActionItemRepository(check).GetClosedAsync([Teacher], 10, CancellationToken.None);

        Assert.Equal([second, first], closed.Select(i => i.SubjectId));
    }
}
