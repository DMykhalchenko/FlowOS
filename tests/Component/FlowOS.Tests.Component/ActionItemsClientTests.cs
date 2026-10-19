using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7311 slice 2b — the client that reads «Потребує дії». Run on the real query handler over a list-backed repository (the InMemory provider cannot sort the struct id the production
// query orders by): what is worth
// checking is what the CLIENT adds — the spaces come from the account, the class names come from ONE batched read per module, and a
// subject that names no class leaves the row without one.
public sealed class ActionItemsClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Actor = Guid.NewGuid();

    private sealed class CountingTitles(IReadOnlyDictionary<ScheduleSlotId, string> titles) : IScheduleSlotTitleLookup
    {
        public List<IReadOnlyCollection<ScheduleSlotId>> Calls { get; } = [];

        public Task<IReadOnlyDictionary<ScheduleSlotId, string>> GetTitlesAsync(IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken cancellationToken)
        {
            Calls.Add(ids);
            return Task.FromResult<IReadOnlyDictionary<ScheduleSlotId, string>>(
                ids.Where(titles.ContainsKey).ToDictionary(id => id, id => titles[id]));
        }
    }

    private sealed class CountingOccurrences(IReadOnlyDictionary<ActOccurrenceId, Guid> slots) : IActOccurrenceSlotLookup
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyDictionary<ActOccurrenceId, Guid>> GetSlotIdsAsync(IReadOnlyCollection<ActOccurrenceId> ids, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<IReadOnlyDictionary<ActOccurrenceId, Guid>>(ids.Where(slots.ContainsKey).ToDictionary(id => id, id => slots[id]));
        }
    }

    // The handler's contract with the store: the open items of these recipients visible at `now`. The ordering is the store's job and
    // is not what this suite checks.
    private sealed class ListItems(IReadOnlyList<ActionItem> items) : IActionItemRepository
    {
        public Task<IReadOnlyList<ActionItem>> GetOpenVisibleAsync(IReadOnlyCollection<string> recipientRefs, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ActionItem>>(
                [.. items.Where(i => i.Status == ActionItemStatus.Open && recipientRefs.Contains(i.RecipientRef) && i.VisibleFromUtc <= now)]);

        public Task<bool> TryAddAsync(ActionItem item, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ActionItem?> FindAsync(TenantId? tenantId, string recipientRef, ActionItemType type, ActionItemSubjectKind subjectKind, Guid subjectId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ActionItem>> GetClosedAsync(IReadOnlyCollection<string> recipientRefs, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ActionItem>> GetOpenBySubjectAsync(ActionItemType type, ActionItemSubjectKind subjectKind, Guid subjectId, string? recipientRef, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ActionItem>> GetDueForExpiryAsync(DateTimeOffset now, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static ActionItem ForActor(ActionItemType type, ActionItemSubjectKind kind, Guid subject, TenantId? tenant = null) =>
        ActionItem.Create(
            tenant, ActionItemRecipient.From(RecipientRef.ForActor(Actor)), type, kind, subject,
            visibleFromUtc: Now.AddHours(-1), now: Now.AddHours(-2), classStartsAtUtc: Now.AddHours(3));

    private static (ActionItemsClient Client, CountingTitles Titles, CountingOccurrences Occurrences) Arrange(
        IReadOnlyList<ActionItem> items, IReadOnlyList<TenantId> spaces,
        IReadOnlyDictionary<ScheduleSlotId, string>? titles = null, IReadOnlyDictionary<ActOccurrenceId, Guid>? occurrences = null)
    {
        var clients = Substitute.For<IClientRepository>();
        clients.GetByLinkedActorAcrossTenantsAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Client>>([]));

        var authority = Substitute.For<ISpaceAuthority>();
        authority.GetSpacesOfAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(spaces));
        authority.IsOwnerOrAdminAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(spaces.Contains(call.ArgAt<TenantId>(1))));

        var titleLookup = new CountingTitles(titles ?? new Dictionary<ScheduleSlotId, string>());
        var occurrenceLookup = new CountingOccurrences(occurrences ?? new Dictionary<ActOccurrenceId, Guid>());

        var provider = new ServiceCollection()
            .AddLogging()
            .AddScoped<IActionItemRepository>(_ => new ListItems(items))
            .AddScoped<ActionItemAudience>()
            .AddScoped<GetOpenActionsQueryHandler>()
            .AddScoped(_ => clients)
            .AddScoped(_ => authority)
            .AddScoped<IScheduleSlotTitleLookup>(_ => titleLookup)
            .AddScoped<IActOccurrenceSlotLookup>(_ => occurrenceLookup)
            .BuildServiceProvider();

        return (new ActionItemsClient(provider.GetRequiredService<IServiceScopeFactory>(), new FixedTime(Now)), titleLookup, occurrenceLookup);
    }

    [Fact]
    public async Task ASlotItem_CarriesTheClassNameAndItsSlot()
    {
        var slot = Guid.NewGuid();
        var (client, _, _) = Arrange(
            [ForActor(ActionItemType.TakeSeat, ActionItemSubjectKind.Slot, slot)], [],
            titles: new Dictionary<ScheduleSlotId, string> { [new ScheduleSlotId(slot)] = "Ранкова хатха" });

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.Equal("Ранкова хатха", row.Title);
        Assert.Equal(slot, row.SlotId);
    }

    [Fact]
    public async Task AnOccurrenceItem_TakesTheNameOfTheClassItBelongsTo()
    {
        var slot = Guid.NewGuid();
        var occurrence = Guid.NewGuid();
        var (client, _, _) = Arrange(
            [ForActor(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, occurrence)], [],
            titles: new Dictionary<ScheduleSlotId, string> { [new ScheduleSlotId(slot)] = "Вечірня віньяса" },
            occurrences: new Dictionary<ActOccurrenceId, Guid> { [new ActOccurrenceId(occurrence)] = slot });

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.Equal("Вечірня віньяса", row.Title);
        Assert.Equal(slot, row.SlotId);
    }

    // The batching claim: N rows are ONE read per module, however many there are, and two items about one class ask for it once.
    [Fact]
    public async Task ManyItems_AreOneBatchPerModule_AndASharedClassIsAskedForOnce()
    {
        var shared = Guid.NewGuid();
        var other = Guid.NewGuid();
        var occurrenceA = Guid.NewGuid();
        var occurrenceB = Guid.NewGuid();
        var (client, titles, occurrences) = Arrange(
            [
                ForActor(ActionItemType.TakeSeat, ActionItemSubjectKind.Slot, shared),
                ForActor(ActionItemType.JoinOnline, ActionItemSubjectKind.Slot, other),
                ForActor(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, occurrenceA),
                ForActor(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, occurrenceB),
            ], [],
            titles: new Dictionary<ScheduleSlotId, string> { [new ScheduleSlotId(shared)] = "А", [new ScheduleSlotId(other)] = "Б" },
            occurrences: new Dictionary<ActOccurrenceId, Guid> { [new ActOccurrenceId(occurrenceA)] = shared, [new ActOccurrenceId(occurrenceB)] = shared });

        var rows = await client.GetOpenAsync(Actor, default);

        Assert.Equal(4, rows.Count);
        Assert.Equal(1, occurrences.Calls);
        var call = Assert.Single(titles.Calls);
        Assert.Equal(2, call.Count);
    }

    [Fact]
    public async Task ASubjectThatNamesNoClass_LeavesTheRowWithoutOne()
    {
        var (client, _, _) = Arrange([ForActor(ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, Guid.NewGuid())], []);

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.Null(row.Title);
        Assert.Null(row.SlotId);
    }

    [Fact]
    public async Task AClassThatIsGone_LeavesTheRowWithoutAName()
    {
        var (client, _, _) = Arrange([ForActor(ActionItemType.TakeSeat, ActionItemSubjectKind.Slot, Guid.NewGuid())], []);

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.Null(row.Title);
        Assert.Null(row.SlotId);
    }

    // Spaces come from the ACCOUNT: an item addressed to a studio the person administers is theirs whichever role they are acting in,
    // and an item for a studio they are not in is not.
    [Fact]
    public async Task ItemsOfEverySpaceThePersonActsIn_AreRead_AndOthersAreNot()
    {
        var mine = new TenantId(Guid.NewGuid());
        var alsoMine = new TenantId(Guid.NewGuid());
        var notMine = new TenantId(Guid.NewGuid());

        ActionItem ForSpace(TenantId space) => ActionItem.Create(
            space, ActionItemRecipient.ForSpace(space), ActionItemType.HallRentalRequest, ActionItemSubjectKind.HallRentalRequest,
            Guid.NewGuid(), visibleFromUtc: Now.AddHours(-1), now: Now.AddHours(-2));

        var (client, _, _) = Arrange([ForSpace(mine), ForSpace(alsoMine), ForSpace(notMine)], [mine, alsoMine]);

        var rows = await client.GetOpenAsync(Actor, default);

        Assert.Equal(2, rows.Count);
    }

    [Fact]
    public async Task NothingOpen_IsAnEmptyList_AndNoLookupRuns()
    {
        var (client, titles, occurrences) = Arrange([], []);

        Assert.Empty(await client.GetOpenAsync(Actor, default));
        Assert.Empty(titles.Calls);
        Assert.Equal(0, occurrences.Calls);
    }
}
