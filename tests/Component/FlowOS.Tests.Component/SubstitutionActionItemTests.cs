// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-255 D21-S3/S4/K11 (#7427) — «Марія просить замінити»: the teacher's item for a substitution request waiting on her, and «Потрібна заміна»: the host's item when
// nobody took the class. Through the real handlers and the real ActionItem repository, fed the payload exactly as the outbox stores it.
public sealed class SubstitutionActionItemTests : IDisposable
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Now.AddDays(3);
    private static readonly PlatformActorId Host = PlatformActorId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private readonly NotificationsDbContext _notifications = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly ISubstitutionRequestRepository _requests = Substitute.For<ISubstitutionRequestRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly FixedTime _time = new(Now);
    private readonly ScheduleSlot _slot;

    public SubstitutionActionItemTests()
    {
        _slot = ScheduleSlot.Create(Studio, "Хатха", new TimeRange(Start, Start.AddHours(1)), 10, "yoga", HallId.New(), StudioInstructorId.New());
        _slot.OpenBooking();
        _slots.FindAsync(_slot.Id, Studio, Arg.Any<CancellationToken>()).Returns(_slot);
    }

    public void Dispose() => _notifications.Dispose();

    private ActionItemRepository Items() => new(_notifications);
    private CreateActionItemHandler Create() => new(Items());
    private ResolveActionItemsHandler Resolve() => new(Items());

    private SubstitutionRequest NewRequest()
    {
        var request = SubstitutionRequest.Request(
            Studio, _slot.Id, SubstitutionScope.ThisClass, null, StudioInstructorId.New(), Teacher, Host, Start, null, Now);
        _requests.FindAsync(Studio, request.Id, Arg.Any<CancellationToken>()).Returns(request);
        return request;
    }

    private static TEvent Raised<TEvent>(SubstitutionRequest request) => request.DomainEvents.OfType<TEvent>().Last();

    private Task SendAsync<TEvent>(ActionItemOutboxHandler<TEvent> handler, TEvent domainEvent) =>
        handler.HandleAsync(OutboxMessage.For(Studio, typeof(TEvent).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

    private Task OpenAsync(SubstitutionRequest request) =>
        SendAsync(new SubstitutionRequestedActionItemHandler(Create(), Resolve(), _requests, _slots, _time), Raised<SubstitutionRequested>(request));

    private Task<List<ActionItem>> AllAsync() => _notifications.ActionItems.AsNoTracking().ToListAsync();

    private async Task<ActionItem?> OfTypeAsync(ActionItemType type) => (await AllAsync()).SingleOrDefault(i => i.Type == type);

    [Fact]
    public async Task APendingRequest_GivesTheAskedTeacherAnItem_WithTheDeadline()
    {
        var request = NewRequest();

        await OpenAsync(request);

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.SubstitutionRequest, item.Type);
        Assert.Equal(ActionItemSubjectKind.SubstitutionRequest, item.SubjectKind);
        Assert.Equal(request.Id.Value, item.SubjectId);
        Assert.Equal(RecipientRef.ForActor(Teacher.Value).ToString(), item.RecipientRef);
        Assert.Equal(Studio, item.TenantId);
        Assert.Equal(request.ResponseDeadlineUtc, item.DeadlineUtc);
        Assert.Equal(Start, item.ClassStartsAtUtc);
    }

    [Fact]
    public async Task ARequestNoLongerPending_GivesNoItem()
    {
        var request = NewRequest();
        request.Decline(Teacher, Now);

        await OpenAsync(request);

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task ARedeliveredRequested_LeavesOneItem()
    {
        var request = NewRequest();

        await OpenAsync(request);
        await OpenAsync(request);

        Assert.Single(await AllAsync());
    }

    [Fact]
    public async Task TheTeachersAnswer_ClosesHerItem()
    {
        var request = NewRequest();
        await OpenAsync(request);
        request.Accept(Teacher, Now.AddHours(1));

        await SendAsync(new SubstitutionAcceptedActionItemHandler(Resolve(), _time), Raised<SubstitutionAccepted>(request));

        Assert.NotEqual(ActionItemStatus.Open, (await OfTypeAsync(ActionItemType.SubstitutionRequest))!.Status);
    }

    [Fact]
    public async Task ADeclinedRequest_ClosesHerItem_AndLeavesTheClassWithTheHost()
    {
        var request = NewRequest();
        await OpenAsync(request);
        request.Decline(Teacher, Now.AddHours(1));

        await SendAsync(new SubstitutionDeclinedActionItemHandler(Resolve(), Create(), _slots, _time), Raised<SubstitutionDeclined>(request));

        Assert.NotEqual(ActionItemStatus.Open, (await OfTypeAsync(ActionItemType.SubstitutionRequest))!.Status);
        var needed = (await OfTypeAsync(ActionItemType.LeaderNeeded))!;
        Assert.Equal(ActionItemRecipient.ForSpace(Studio).ToString(), needed.RecipientRef);
        Assert.Equal(ActionItemSubjectKind.Slot, needed.SubjectKind);
        Assert.Equal(_slot.Id.Value, needed.SubjectId);
        Assert.Equal(Start, needed.DeadlineUtc);
        Assert.Equal(ActionItemStatus.Open, needed.Status);
    }

    [Fact]
    public async Task AnExpiredRequest_ClosesHerItemAsExpired_AndLeavesTheClassWithTheHost()
    {
        var request = NewRequest();
        await OpenAsync(request);
        request.Expire(request.ResponseDeadlineUtc);

        await SendAsync(new SubstitutionExpiredActionItemHandler(Resolve(), Create(), _slots, _time), Raised<SubstitutionExpired>(request));

        Assert.Equal(ActionItemStatus.Expired, (await OfTypeAsync(ActionItemType.SubstitutionRequest))!.Status);
        Assert.Equal(ActionItemStatus.Open, (await OfTypeAsync(ActionItemType.LeaderNeeded))!.Status);
    }

    [Fact]
    public async Task AWithdrawnRequest_ClosesHerItem_AndMakesNoItemForTheHost()
    {
        var request = NewRequest();
        await OpenAsync(request);
        request.Cancel(Host, Now.AddHours(1));

        await SendAsync(new SubstitutionCancelledActionItemHandler(Resolve(), _time), Raised<SubstitutionCancelled>(request));

        Assert.NotEqual(ActionItemStatus.Open, (await OfTypeAsync(ActionItemType.SubstitutionRequest))!.Status);
        Assert.Null(await OfTypeAsync(ActionItemType.LeaderNeeded));
    }

    [Fact]
    public async Task AskingAnotherTeacher_ClosesTheHostsItem()
    {
        var first = NewRequest();
        await OpenAsync(first);
        first.Decline(Teacher, Now.AddHours(1));
        await SendAsync(new SubstitutionDeclinedActionItemHandler(Resolve(), Create(), _slots, _time), Raised<SubstitutionDeclined>(first));
        var second = NewRequest();

        await OpenAsync(second);

        Assert.NotEqual(ActionItemStatus.Open, (await OfTypeAsync(ActionItemType.LeaderNeeded))!.Status);
    }

    [Fact]
    public async Task TheClassGettingANewLeader_ClosesTheHostsItem()
    {
        var request = NewRequest();
        await OpenAsync(request);
        request.Expire(request.ResponseDeadlineUtc);
        await SendAsync(new SubstitutionExpiredActionItemHandler(Resolve(), Create(), _slots, _time), Raised<SubstitutionExpired>(request));

        _slot.ReplaceLeader(StudioInstructorId.New(), Now);
        await SendAsync(new SlotLeaderReplacedActionItemHandler(Resolve(), _time), _slot.DomainEvents.OfType<SlotLeaderReplaced>().Single());

        Assert.NotEqual(ActionItemStatus.Open, (await OfTypeAsync(ActionItemType.LeaderNeeded))!.Status);
    }

    [Fact]
    public async Task TheLeaderSayingSheCannotCome_LeavesTheClassWithTheHost_AndTheNewLeaderClosesIt()
    {
        _slot.ReportLeaderCannotCome(_slot.InstructorId!.Value, Now);
        var reported = _slot.DomainEvents.OfType<SlotLeaderCannotCome>().Single();

        await SendAsync(new SlotLeaderCannotComeActionItemHandler(Create(), _slots, _time), reported);
        await SendAsync(new SlotLeaderCannotComeActionItemHandler(Create(), _slots, _time), reported);

        var needed = (await OfTypeAsync(ActionItemType.LeaderNeeded))!;
        Assert.Equal(ActionItemRecipient.ForSpace(Studio).ToString(), needed.RecipientRef);
        Assert.Equal(_slot.Id.Value, needed.SubjectId);
        Assert.Equal(Start, needed.DeadlineUtc);
        Assert.Equal(ActionItemStatus.Open, needed.Status);

        _slot.ReplaceLeader(StudioInstructorId.New(), Now.AddHours(1));
        await SendAsync(new SlotLeaderReplacedActionItemHandler(Resolve(), _time), _slot.DomainEvents.OfType<SlotLeaderReplaced>().Single());

        Assert.NotEqual(ActionItemStatus.Open, (await OfTypeAsync(ActionItemType.LeaderNeeded))!.Status);
    }

    [Fact]
    public async Task ALeaderReportOfAClassThatHasBegun_GetsNoItemForTheHost()
    {
        _slot.ReportLeaderCannotCome(_slot.InstructorId!.Value, Now);
        var late = new FixedTime(Start.AddMinutes(5));

        await SendAsync(new SlotLeaderCannotComeActionItemHandler(Create(), _slots, late), _slot.DomainEvents.OfType<SlotLeaderCannotCome>().Single());

        Assert.Null(await OfTypeAsync(ActionItemType.LeaderNeeded));
    }

    [Fact]
    public async Task AClassThatHasBegun_GetsNoItemForTheHost()
    {
        var request = NewRequest();
        request.Expire(request.ResponseDeadlineUtc);
        var late = new FixedTime(Start.AddMinutes(5));

        await SendAsync(new SubstitutionExpiredActionItemHandler(Resolve(), Create(), _slots, late), Raised<SubstitutionExpired>(request));

        Assert.Null(await OfTypeAsync(ActionItemType.LeaderNeeded));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
