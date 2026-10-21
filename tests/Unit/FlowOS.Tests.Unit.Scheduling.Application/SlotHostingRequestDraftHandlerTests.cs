// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// D21-O3 — the teacher's draft of a request to a foreign studio: saved without being sent (the wizard's own «Чернетка», no new store), read by its author
// and by nobody else, and turned into the studio's pending request only by «Надіслати студії».
public sealed class SlotHostingRequestDraftHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow.AddMinutes(5);
    private static readonly DateTimeOffset Start = Now.AddDays(1);

    private readonly FakeScheduleSlotRepository _slots = new();
    private readonly FakeSlotHostingRequestRepository _requests = new();

    private async Task<ScheduleSlotId> SaveDraftAsync(
        DateTimeOffset? start = null, int? capacity = 10, string? discipline = "Hatha", PlatformActorId? by = null, TenantId? tenant = null, HallId? hall = null)
        => await new CreateScheduleSlotDraftHandler(_slots, new FakeHallRepository()).HandleAsync(
            new CreateScheduleSlotDraftCommand(
                tenant, "Гостьове заняття", by ?? Teacher, start, start?.AddHours(1), capacity, discipline, hall,
                Organizer: SlotOrganizer.HostStudio(Studio)),
            CancellationToken.None);

    private SendSlotHostingRequestFromDraftHandler Sender() => new(_slots, _requests, new FixedTimeProvider(Now));

    [Fact]
    public async Task ADraftOfARequest_IsSaved_AsTheTeachersOwnDraft()
    {
        var id = await SaveDraftAsync(Start);

        var draft = (await _slots.FindByIdAsync(id, CancellationToken.None))!;
        Assert.True(draft.IsHostingRequestDraft);
        Assert.Equal(SlotOwner.Practitioner(Teacher), draft.Owner);
        Assert.Null(draft.TenantId);
    }

    // The author reads it; the asked studio and anybody else do not: nothing is reachable through the studio's tenant, and the edit read answers only its owner.
    [Fact]
    public async Task OnlyTheAuthor_CanReadTheDraft()
    {
        var id = await SaveDraftAsync(Start);

        Assert.Null(await _slots.FindAsync(id, Studio, CancellationToken.None));
        Assert.Empty(await _slots.GetByTenantAsync(Studio, 0, 50, CancellationToken.None));
        Assert.Equal(0, await _slots.CountByTenantAsync(Studio, CancellationToken.None));

        var edit = new GetSlotForEditHandler(_slots);
        Assert.NotNull(await edit.HandleAsync(new GetSlotForEditQuery(null, id, Teacher), CancellationToken.None));
        Assert.Null(await edit.HandleAsync(new GetSlotForEditQuery(null, id, PlatformActorId.New()), CancellationToken.None));
        Assert.Null(await edit.HandleAsync(new GetSlotForEditQuery(null, id, null), CancellationToken.None));
        Assert.Null(await edit.HandleAsync(new GetSlotForEditQuery(Studio, id), CancellationToken.None));
    }

    [Fact]
    public async Task UntilItIsSent_TheStudioHasNoRequest()
    {
        await SaveDraftAsync(Start);

        Assert.Empty(_requests.Store);
    }

    [Fact]
    public async Task SendingIt_FilesAPendingRequest_AndConsumesTheDraft()
    {
        var id = await SaveDraftAsync(Start);

        var request = await Sender().HandleAsync(new SendSlotHostingRequestFromDraftCommand(id, Teacher), CancellationToken.None);

        Assert.Equal(SlotHostingStatus.Pending, request.Status);
        Assert.Equal(Studio, request.TenantId);
        Assert.Equal(Teacher, request.RequesterActorId);
        Assert.Equal("Гостьове заняття", request.Title);
        Assert.Equal(Start, request.ProposedRange.StartUtc);
        Assert.Single(_requests.Store);
        Assert.Null(await _slots.FindByIdAsync(id, CancellationToken.None));
    }

    [Fact]
    public async Task SomeoneElsesDraft_ReadsAsNotFound_AndStaysUntouched()
    {
        var id = await SaveDraftAsync(Start);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Sender().HandleAsync(new SendSlotHostingRequestFromDraftCommand(id, PlatformActorId.New()), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.NotNull(await _slots.FindByIdAsync(id, CancellationToken.None));
        Assert.Empty(_requests.Store);
    }

    [Fact]
    public async Task AnOrdinaryDraft_CannotBeSentAsARequest()
    {
        var id = await new CreateScheduleSlotDraftHandler(_slots, new FakeHallRepository()).HandleAsync(
            new CreateScheduleSlotDraftCommand(null, "Особисто", Teacher), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Sender().HandleAsync(new SendSlotHostingRequestFromDraftCommand(id, Teacher), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
    }

    [Fact]
    public async Task ADraftWithoutATimeOrADiscipline_IsNotSent_AndIsKept()
    {
        var noTime = await SaveDraftAsync(start: null);
        var noDiscipline = await SaveDraftAsync(Start, discipline: null);

        foreach (var id in new[] { noTime, noDiscipline })
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Sender().HandleAsync(new SendSlotHostingRequestFromDraftCommand(id, Teacher), CancellationToken.None));
            Assert.Equal("schedule.hosting_request_incomplete", ex.Message);
            Assert.NotNull(await _slots.FindByIdAsync(id, CancellationToken.None));
        }

        Assert.Empty(_requests.Store);
    }

    [Fact]
    public async Task SendingTwiceForTheSameStart_AnswersWithTheRequestAlreadyPending()
    {
        var first = await SaveDraftAsync(Start);
        var second = await SaveDraftAsync(Start);

        var a = await Sender().HandleAsync(new SendSlotHostingRequestFromDraftCommand(first, Teacher), CancellationToken.None);
        var b = await Sender().HandleAsync(new SendSlotHostingRequestFromDraftCommand(second, Teacher), CancellationToken.None);

        Assert.Same(a, b);
        Assert.Single(_requests.Store);
        Assert.Null(await _slots.FindByIdAsync(second, CancellationToken.None));
    }

    // What would put the draft where a studio could see it, or ask a foreign studio's roster, is refused at the door rather than quietly dropped.
    [Fact]
    public async Task ADraftOfARequest_RefusesATenant_AHall_AndNoAuthor()
    {
        var tenant = await Assert.ThrowsAsync<InvalidOperationException>(() => SaveDraftAsync(Start, tenant: TenantId.New()));
        var hall = await Assert.ThrowsAsync<InvalidOperationException>(() => SaveDraftAsync(Start, hall: HallId.New()));
        var noAuthor = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CreateScheduleSlotDraftHandler(_slots, new FakeHallRepository()).HandleAsync(
                new CreateScheduleSlotDraftCommand(null, "X", null, Organizer: SlotOrganizer.HostStudio(Studio)), CancellationToken.None));

        Assert.Equal("schedule.hosting_request_draft_is_personal", tenant.Message);
        Assert.Equal("schedule.hosting_request_draft_is_personal", hall.Message);
        Assert.Equal("slot_hosting.requester_required", noAuthor.Message);
    }
}
