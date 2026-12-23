using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// D24-Q9a, Q14 — the lifecycle through the handlers: idempotent create, close by subject, expire, and the read that checks a
// space once per request and never trusts the reader's own list of spaces.
public sealed class ActionItemHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly Guid Occurrence = Guid.NewGuid();
    private static readonly TenantId Space = TenantId.New();

    private readonly FakeActionItems _items = new();
    private readonly FakeSpaces _spaces = new();
    private readonly IPlatformNotificationPreferenceRepository _preferences = Substitute.For<IPlatformNotificationPreferenceRepository>();

    private CreateActionItemCommand Mark(
        TenantId? tenant, ActionItemRecipient recipient, Guid? subject = null, DateTimeOffset? visibleFrom = null,
        DateTimeOffset? deadline = null, DateTimeOffset? classStart = null) =>
        new(tenant, recipient, ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, subject ?? Occurrence,
            visibleFrom ?? Now, deadline, classStart, Now);

    private static ActionItemRecipient Actor(PlatformActorId actor) => RecipientRef.ForActor(actor.Value);

    private Task<bool> CreateAsync(CreateActionItemCommand command) =>
        new CreateActionItemHandler(_items).HandleAsync(command, default);

    private ActionItemReader ReaderOf(PlatformActorId actor, params TenantId[] spaces) =>
        new(actor, [Actor(actor).Value], spaces);

    private Task<IReadOnlyList<ActionItemDto>> OpenAsync(ActionItemReader reader, DateTimeOffset? now = null) =>
        new GetOpenActionsQueryHandler(_items, new ActionItemAudience(_spaces), _preferences).HandleAsync(new GetOpenActionsQuery(reader, now ?? Now), default);

    [Fact]
    public async Task Create_StoresTheItem_AndARedeliveryStoresNothing()
    {
        var tenant = TenantId.New();

        Assert.True(await CreateAsync(Mark(tenant, Actor(Teacher))));
        Assert.False(await CreateAsync(Mark(tenant, Actor(Teacher))));

        Assert.Single(_items.All);
    }

    [Fact]
    public async Task AMarkItemOfAClassWithNoStudio_IsNotOpen_AndIsNotCounted()
    {
        await CreateAsync(Mark(null, Actor(Teacher), subject: Guid.NewGuid()));
        await CreateAsync(Mark(Space, Actor(Teacher), subject: Guid.NewGuid()));
        var reader = ReaderOf(Teacher);

        var list = await OpenAsync(reader);

        Assert.Equal(Space.Value, Assert.Single(list).TenantId);
    }

    private async Task<ActionItemReader> ReaderWithASeekAskAsync()
    {
        await CreateAsync(new CreateActionItemCommand(
            null, Actor(Teacher), ActionItemType.TeacherSeekRequest, ActionItemSubjectKind.TeacherSeekRequest, Guid.NewGuid(), Now, null, null, Now));
        await CreateAsync(Mark(Space, Actor(Teacher)));
        return ReaderOf(Teacher);
    }

    private void SpaceRequests(bool enabled) =>
        _preferences.FindAsync(Teacher, PushSettingsCatalog.SpaceSeekKey, NotificationChannel.WebPush, Arg.Any<CancellationToken>())
            .Returns(PlatformNotificationPreference.Create(Teacher, PushSettingsCatalog.SpaceSeekKey, NotificationChannel.WebPush, enabled, isMandatory: false));

    [Fact]
    public async Task ASpaceSeekRow_IsNotOpen_WhileThePersonHasSpaceRequestsOff_AndReturnsWhenSwitchedOn()
    {
        var reader = await ReaderWithASeekAskAsync();

        SpaceRequests(enabled: false);
        Assert.Equal(ActionItemType.MarkAttendance, Assert.Single(await OpenAsync(reader)).Type);

        SpaceRequests(enabled: true);
        Assert.Equal(2, (await OpenAsync(reader)).Count);
    }

    [Fact]
    public async Task ASpaceSeekRow_IsOpen_WhenThePersonNeverTouchedTheSwitch()
    {
        var reader = await ReaderWithASeekAskAsync();

        Assert.Equal(2, (await OpenAsync(reader)).Count);
    }

    [Fact]
    public async Task ARedeliveredCreatingEvent_AfterTheResolution_DoesNotReopenTheItem()
    {
        var tenant = TenantId.New();
        await CreateAsync(Mark(tenant, Actor(Teacher)));
        await new ResolveActionItemsHandler(_items).HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Occurrence, Now), default);

        Assert.False(await CreateAsync(Mark(tenant, Actor(Teacher))));

        Assert.Equal(ActionItemStatus.Done, Assert.Single(_items.All).Status);
        Assert.Empty(await OpenAsync(ReaderOf(Teacher), Now.AddDays(1)));
    }

    private CreateActionItemCommand Refund(Guid payment, DateTimeOffset owedAt) =>
        new(Space, ActionItemRecipient.ForSpace(Space), ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, payment, owedAt, null, null, owedAt);

    private Task ReturnedAsync(Guid payment, DateTimeOffset at) =>
        new ResolveActionItemsHandler(_items).HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, payment, at), default);

    // #12322 — the same charge can owe twice: the difference of a move, then the rest when the booking is cancelled.
    [Fact]
    public async Task ALaterRefundObligation_AfterTheFirstWasReturned_GivesANewOpenItem()
    {
        var payment = Guid.NewGuid();
        await CreateAsync(Refund(payment, Now));
        await ReturnedAsync(payment, Now.AddMinutes(5));

        Assert.True(await CreateAsync(Refund(payment, Now.AddDays(1))));

        var item = Assert.Single(_items.All);
        Assert.Equal(ActionItemStatus.Open, item.Status);
        Assert.Equal(Now.AddDays(1), item.VisibleFromUtc);
    }

    // The stored time comes back from PostgreSQL cut to microseconds, so the same event is a hair «later» than its own item.
    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(-36_000_000_000)]
    public async Task ARedeliveredRefundObligation_OrAnEarlierOne_DoesNotReopenTheReturnedItem(long ticksAfter)
    {
        var payment = Guid.NewGuid();
        await CreateAsync(Refund(payment, Now));
        await ReturnedAsync(payment, Now.AddMinutes(5));

        Assert.False(await CreateAsync(Refund(payment, Now.AddTicks(ticksAfter))));

        Assert.Equal(ActionItemStatus.Done, Assert.Single(_items.All).Status);
    }

    [Fact]
    public async Task ALaterRefundObligation_WhileTheItemIsStillOpen_ChangesNothing()
    {
        var payment = Guid.NewGuid();
        await CreateAsync(Refund(payment, Now));

        Assert.False(await CreateAsync(Refund(payment, Now.AddDays(1))));

        Assert.Equal(Now, Assert.Single(_items.All).VisibleFromUtc);
    }

    [Fact]
    public async Task Resolve_ClosesTheItemOfEveryRecipientOfTheSubject_AndNoOtherSubject()
    {
        var other = PlatformActorId.New();
        await CreateAsync(Mark(Space, Actor(Teacher)));
        await CreateAsync(Mark(Space, Actor(other)));
        await CreateAsync(Mark(Space, Actor(Teacher), subject: Guid.NewGuid()));

        var closed = await new ResolveActionItemsHandler(_items).HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Occurrence, Now), default);

        Assert.Equal(2, closed);
        Assert.Equal(1, _items.All.Count(i => i.IsOpen));
    }

    [Fact]
    public async Task Resolve_WithARecipient_ClosesOnlyThatPersonsItem()
    {
        var other = PlatformActorId.New();
        await CreateAsync(Mark(Space, Actor(Teacher)));
        await CreateAsync(Mark(Space, Actor(other)));

        var closed = await new ResolveActionItemsHandler(_items).HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Occurrence, Now,
                RecipientRef: Actor(other).Value),
            default);

        Assert.Equal(1, closed);
        Assert.True(_items.All.Single(i => i.RecipientRef == Actor(Teacher).Value).IsOpen);
    }

    [Fact]
    public async Task Resolve_AsExpired_ClosesTheItemAsExpired_NotAsDone()
    {
        await CreateAsync(Mark(Space, Actor(Teacher)));

        await new ResolveActionItemsHandler(_items).HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Occurrence, Now, AsExpired: true),
            default);

        Assert.Equal(ActionItemStatus.Expired, Assert.Single(_items.All).Status);
    }

    [Fact]
    public async Task Resolve_RecordsWhoClosedIt_TheEventByDefault_AndThePersonWhenTheCommandSaysSo()
    {
        await CreateAsync(Mark(Space, Actor(Teacher)));
        await new ResolveActionItemsHandler(_items).HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Occurrence, Now), default);
        Assert.Equal(ActionItemClosedBy.Event, Assert.Single(_items.All).ClosedBy);

        var other = Guid.NewGuid();
        await CreateAsync(new CreateActionItemCommand(
            Space, ActionItemRecipient.ForSpace(Space), ActionItemType.AlarmUnended, ActionItemSubjectKind.Space, other, Now, null, null, Now));
        await new ResolveActionItemsHandler(_items).HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.AlarmUnended, ActionItemSubjectKind.Space, other, Now, ClosedBy: ActionItemClosedBy.Person), default);

        Assert.Equal(ActionItemClosedBy.Person, _items.All.Single(i => i.Type == ActionItemType.AlarmUnended).ClosedBy);
    }

    [Fact]
    public async Task Resolve_AsExpired_LeavesAnAlreadyDoneItemDone()
    {
        await CreateAsync(Mark(Space, Actor(Teacher)));
        var handler = new ResolveActionItemsHandler(_items);
        await handler.HandleAsync(new ResolveActionItemsCommand(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Occurrence, Now), default);

        await handler.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Occurrence, Now.AddHours(1), AsExpired: true),
            default);

        Assert.Equal(ActionItemStatus.Done, Assert.Single(_items.All).Status);
    }

    [Fact]
    public async Task Resolve_Twice_ClosesNothingTheSecondTime()
    {
        await CreateAsync(Mark(Space, Actor(Teacher)));
        var command = new ResolveActionItemsCommand(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Occurrence, Now);
        var handler = new ResolveActionItemsHandler(_items);

        await handler.HandleAsync(command, default);

        Assert.Equal(0, await handler.HandleAsync(command, default));
    }

    [Fact]
    public async Task Expire_ClosesOnlyTheItemsWhoseDeadlineHasPassed()
    {
        await CreateAsync(Mark(Space, Actor(Teacher), subject: Guid.NewGuid(), deadline: Now.AddHours(1)));
        await CreateAsync(Mark(Space, Actor(Teacher), subject: Guid.NewGuid(), deadline: Now.AddHours(3)));
        await CreateAsync(Mark(Space, Actor(Teacher), subject: Guid.NewGuid()));

        var expired = await new ExpireDueActionItemsHandler(_items).HandleAsync(new ExpireDueActionItemsCommand(Now.AddHours(2), 100), default);

        Assert.Equal(1, expired);
        Assert.Equal(2, _items.All.Count(i => i.IsOpen));
    }

    [Fact]
    public async Task Expire_WorksABatchAtATime()
    {
        for (var i = 0; i < 5; i++)
            await CreateAsync(Mark(Space, Actor(Teacher), subject: Guid.NewGuid(), deadline: Now.AddMinutes(i + 1)));

        var first = await new ExpireDueActionItemsHandler(_items).HandleAsync(new ExpireDueActionItemsCommand(Now.AddHours(1), 2), default);

        Assert.Equal(2, first);
        Assert.Equal(3, _items.All.Count(i => i.IsOpen));
    }

    [Fact]
    public async Task OpenActions_AreOrderedByDeadline_ThenClassTime_ThoseWithNoneLast()
    {
        var late = Guid.NewGuid();
        var soon = Guid.NewGuid();
        var sameDeadlineEarlyClass = Guid.NewGuid();
        var sameDeadlineLateClass = Guid.NewGuid();
        var none = Guid.NewGuid();
        await CreateAsync(Mark(Space, Actor(Teacher), subject: none));
        await CreateAsync(Mark(Space, Actor(Teacher), subject: late, deadline: Now.AddDays(3)));
        await CreateAsync(Mark(Space, Actor(Teacher), subject: sameDeadlineLateClass, deadline: Now.AddDays(1), classStart: Now.AddHours(9)));
        await CreateAsync(Mark(Space, Actor(Teacher), subject: soon, deadline: Now.AddHours(2)));
        await CreateAsync(Mark(Space, Actor(Teacher), subject: sameDeadlineEarlyClass, deadline: Now.AddDays(1), classStart: Now.AddHours(8)));

        var open = await OpenAsync(ReaderOf(Teacher));

        Assert.Equal([soon, sameDeadlineEarlyClass, sameDeadlineLateClass, late, none], open.Select(o => o.SubjectId));
    }

    [Fact]
    public async Task AnItemIsNotShownBeforeItsVisibleFrom_AndIsShownFromThen()
    {
        await CreateAsync(Mark(Space, Actor(Teacher), visibleFrom: Now.AddHours(1)));

        Assert.Empty(await OpenAsync(ReaderOf(Teacher)));
        Assert.Single(await OpenAsync(ReaderOf(Teacher), Now.AddHours(1)));
    }

    [Fact]
    public async Task AMarkMadeBeforeTheClassEnds_ClosesTheItemBeforeItEverAppears()
    {
        await CreateAsync(Mark(Space, Actor(Teacher), visibleFrom: Now.AddHours(1)));
        await new ResolveActionItemsHandler(_items).HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Occurrence, Now), default);

        Assert.Empty(await OpenAsync(ReaderOf(Teacher), Now.AddHours(2)));
    }

    [Fact]
    public async Task ASpaceItem_IsSeenByAPersonOfTheSpace_AndByNobodyElse()
    {
        var space = TenantId.New();
        var admin = PlatformActorId.New();
        var stranger = PlatformActorId.New();
        _spaces.Allow(admin, space);
        await CreateAsync(Mark(space, ActionItemRecipient.ForSpace(space)));

        Assert.Single(await OpenAsync(ReaderOf(admin, space)));
        Assert.Empty(await OpenAsync(ReaderOf(stranger, space)));
    }

    [Fact]
    public async Task APersonAddedLater_SeesTheItemsAlreadyOpen_AndOneRemovedStopsSeeingThem()
    {
        var space = TenantId.New();
        var later = PlatformActorId.New();
        await CreateAsync(Mark(space, ActionItemRecipient.ForSpace(space)));

        Assert.Empty(await OpenAsync(ReaderOf(later, space)));
        _spaces.Allow(later, space);
        Assert.Single(await OpenAsync(ReaderOf(later, space)));
        _spaces.Revoke(later, space);
        Assert.Empty(await OpenAsync(ReaderOf(later, space)));
    }

    [Fact]
    public async Task ASpaceTheReaderNamesButIsNotIn_IsNeverTrusted()
    {
        var space = TenantId.New();
        var stranger = PlatformActorId.New();
        await CreateAsync(Mark(space, ActionItemRecipient.ForSpace(space)));

        var open = await OpenAsync(ReaderOf(stranger, space, TenantId.New()));

        Assert.Empty(open);
    }

    [Fact]
    public async Task EachSpace_IsCheckedOncePerRequest_HoweverManyTimesItIsNamed()
    {
        var space = TenantId.New();
        var admin = PlatformActorId.New();
        _spaces.Allow(admin, space);

        await OpenAsync(ReaderOf(admin, space, space, space));

        Assert.Equal(1, _spaces.Checks);
    }

    [Fact]
    public async Task TheBadgeCount_IsTheLengthOfTheList_ForTheSameReader()
    {
        var space = TenantId.New();
        var admin = PlatformActorId.New();
        _spaces.Allow(admin, space);
        await CreateAsync(Mark(space, ActionItemRecipient.ForSpace(space), subject: Guid.NewGuid()));
        await CreateAsync(Mark(Space, Actor(admin), subject: Guid.NewGuid()));
        await CreateAsync(Mark(Space, Actor(admin), subject: Guid.NewGuid(), visibleFrom: Now.AddDays(1)));
        var reader = ReaderOf(admin, space);

        var list = await OpenAsync(reader);

        Assert.Equal(2, list.Count);
    }

    [Fact]
    public async Task ClosedActions_AreReturnedAsInformationalRows_NewestFirst()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await CreateAsync(Mark(Space, Actor(Teacher), subject: a));
        await CreateAsync(Mark(Space, Actor(Teacher), subject: b));
        var resolve = new ResolveActionItemsHandler(_items);
        await resolve.HandleAsync(new ResolveActionItemsCommand(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, a, Now), default);
        await resolve.HandleAsync(new ResolveActionItemsCommand(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, b, Now.AddMinutes(5)), default);

        var closed = await new GetClosedActionsQueryHandler(_items, new ActionItemAudience(_spaces))
            .HandleAsync(new GetClosedActionsQuery(ReaderOf(Teacher), 10), default);

        Assert.Equal([b, a], closed.Select(c => c.SubjectId));
        Assert.All(closed, c => Assert.Equal(ActionItemStatus.Done, c.Status));
    }

    [Fact]
    public async Task APersonalItem_IsNotSeenByAnotherPerson()
    {
        await CreateAsync(Mark(Space, Actor(Teacher)));

        Assert.Empty(await OpenAsync(ReaderOf(PlatformActorId.New())));
    }

    private DismissActionItemHandler Dismisser() =>
        new(new GetOpenActionsQueryHandler(_items, new ActionItemAudience(_spaces), _preferences), new ResolveActionItemsHandler(_items));

    private Task CreateUnpaidAsync(TenantId space, Guid booking) =>
        CreateAsync(new CreateActionItemCommand(
            space, ActionItemRecipient.ForSpace(space), ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, booking, Now, null, null, Now));

    [Fact]
    public async Task Dismiss_ClosesAnUnpaidBookingsItemAsExpired_ForASpaceAdministrator()
    {
        var booking = Guid.NewGuid();
        _spaces.Allow(Teacher, Space);
        await CreateUnpaidAsync(Space, booking);
        var reader = ReaderOf(Teacher, Space);
        var item = Assert.Single(await OpenAsync(reader));

        Assert.True(await Dismisser().HandleAsync(new DismissActionItemCommand(reader, item.Id, Now), default));

        Assert.Empty(await OpenAsync(reader));
        Assert.Equal(ActionItemStatus.Expired, Assert.Single(_items.All).Status);
        Assert.Equal(ActionItemClosedBy.Person, Assert.Single(_items.All).ClosedBy);   // D52-T1: «Прибрати» is a person's doing, and the closed row says so
    }

    [Fact]
    public async Task Dismiss_RefusesAnItemOfAnotherSpace_AndLeavesItOpen()
    {
        var other = TenantId.New();
        await CreateUnpaidAsync(other, Guid.NewGuid());
        var stranger = PlatformActorId.New();
        var strangersReader = ReaderOf(stranger);
        var theirs = Assert.Single(_items.All);

        Assert.False(await Dismisser().HandleAsync(new DismissActionItemCommand(strangersReader, theirs.Id.Value, Now), default));

        Assert.True(Assert.Single(_items.All).IsOpen);
    }

    [Fact]
    public async Task Dismiss_RefusesAnyOtherItemType()
    {
        _spaces.Allow(Teacher, Space);
        await CreateAsync(Mark(Space, ActionItemRecipient.ForSpace(Space)));
        var reader = ReaderOf(Teacher, Space);
        var item = Assert.Single(await OpenAsync(reader));

        Assert.False(await Dismisser().HandleAsync(new DismissActionItemCommand(reader, item.Id, Now), default));

        Assert.True(Assert.Single(_items.All).IsOpen);
    }

    private sealed class FakeSpaces : ISpaceAuthority
    {
        private readonly HashSet<(Guid, Guid)> _allowed = [];

        public int Checks { get; private set; }

        public void Allow(PlatformActorId actor, TenantId space) => _allowed.Add((actor.Value, space.Value));

        public void Revoke(PlatformActorId actor, TenantId space) => _allowed.Remove((actor.Value, space.Value));

        public Task<bool> IsOwnerOrAdminAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken)
        {
            Checks++;
            return Task.FromResult(_allowed.Contains((actor.Value, space.Value)));
        }

        public Task<IReadOnlyList<PlatformActorId>> GetOwnersAndAdminsAsync(TenantId space, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlatformActorId>>([.. _allowed.Where(a => a.Item2 == space.Value).Select(a => new PlatformActorId(a.Item1))]);

        public Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TenantId>>([.. _allowed.Where(a => a.Item1 == actor.Value).Select(a => new TenantId(a.Item2))]);
    }

    private sealed class FakeActionItems : IActionItemRepository
    {
        private readonly List<ActionItem> _all = [];

        public IReadOnlyList<ActionItem> All => _all;

        public Task<bool> TryAddAsync(ActionItem item, CancellationToken cancellationToken)
        {
            if (_all.Any(a => a.TenantId == item.TenantId && a.RecipientRef == item.RecipientRef && a.Type == item.Type
                              && a.SubjectKind == item.SubjectKind && a.SubjectId == item.SubjectId))
                return Task.FromResult(false);

            _all.Add(item);
            return Task.FromResult(true);
        }

        public Task<ActionItem?> FindAsync(
            TenantId? tenantId, string recipientRef, ActionItemType type, ActionItemSubjectKind subjectKind, Guid subjectId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_all.FirstOrDefault(a => a.TenantId == tenantId && a.RecipientRef == recipientRef && a.Type == type
                                                     && a.SubjectKind == subjectKind && a.SubjectId == subjectId));

        public Task<IReadOnlyList<ActionItem>> GetOpenVisibleAsync(
            IReadOnlyCollection<string> recipientRefs, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ActionItem>>(_all
                .Where(a => recipientRefs.Contains(a.RecipientRef) && a.IsVisibleAt(now))
                .OrderBy(a => a.DeadlineUtc is null)
                .ThenBy(a => a.DeadlineUtc)
                .ThenBy(a => a.ClassStartsAtUtc is null)
                .ThenBy(a => a.ClassStartsAtUtc)
                .ThenBy(a => a.CreatedAtUtc)
                .ToList());

        public Task<IReadOnlyList<ActionItem>> GetClosedAsync(
            IReadOnlyCollection<string> recipientRefs, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ActionItem>>(_all
                .Where(a => recipientRefs.Contains(a.RecipientRef) && !a.IsOpen)
                .OrderByDescending(a => a.ClosedAtUtc)
                .Take(take)
                .ToList());

        public Task<IReadOnlyList<ActionItem>> GetOpenBySubjectAsync(
            ActionItemType type, ActionItemSubjectKind subjectKind, Guid subjectId, string? recipientRef, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ActionItem>>(_all
                .Where(a => a.IsOpen && a.Type == type && a.SubjectKind == subjectKind && a.SubjectId == subjectId
                            && (recipientRef is null || a.RecipientRef == recipientRef))
                .ToList());

        public Task<IReadOnlyList<Guid>> GetOpenSubjectIdsAsync(ActionItemType type, ActionItemSubjectKind subjectKind, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(_all.Where(a => a.IsOpen && a.Type == type && a.SubjectKind == subjectKind).Select(a => a.SubjectId).Distinct().ToList());

        public Task<IReadOnlyList<ActionItem>> GetForSpacesAsync(IReadOnlyCollection<ActionItemType> types, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ActionItem>>(_all.Where(a => types.Contains(a.Type) && a.RecipientRef.StartsWith(ActionItemRecipient.SpaceKind + ":", StringComparison.Ordinal)).ToList());

        public Task<IReadOnlyList<ActionItem>> GetOpenWithDeadlineBetweenAsync(
            IReadOnlyCollection<ActionItemType> types, DateTimeOffset from, DateTimeOffset to, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ActionItem>>(_all
                .Where(a => a.IsOpen && types.Contains(a.Type) && a.DeadlineUtc > from && a.DeadlineUtc <= to)
                .OrderBy(a => a.DeadlineUtc)
                .Take(take)
                .ToList());

        public Task<IReadOnlyList<ActionItem>> GetDueForExpiryAsync(DateTimeOffset now, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ActionItem>>(_all
                .Where(a => a.IsOpen && a.DeadlineUtc is { } d && d <= now)
                .OrderBy(a => a.DeadlineUtc)
                .Take(take)
                .ToList());

        public Task<IReadOnlyList<ActionItem>> GetByRecipientAcrossTenantsAsync(string recipientRef, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ActionItem>>([.. _all.Where(a => a.RecipientRef == recipientRef)]);

        public Task RemoveAsync(ActionItem item, CancellationToken cancellationToken)
        {
            _all.Remove(item);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
