// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #8266 c — the teacher reopens her draft of a request: it is read by her alone, saved again in place (never a second draft), and sent as the same draft.
public sealed class ReviseHostingRequestDraftHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow.AddMinutes(5);
    private static readonly DateTimeOffset Start = Now.AddDays(1);

    private readonly FakeScheduleSlotRepository _slots = new();
    private readonly FakeSlotHostingRequestRepository _requests = new();

    private async Task<ScheduleSlotId> SaveDraftAsync(DateTimeOffset? start = null, PlatformActorId? by = null)
        => await new CreateScheduleSlotDraftHandler(_slots, new FakeHallRepository()).HandleAsync(
            new CreateScheduleSlotDraftCommand(
                null, "Гостьове заняття", by ?? Teacher, start, start?.AddHours(1), start is null ? null : 10, start is null ? null : "Hatha", null,
                Organizer: SlotOrganizer.HostStudio(Studio)),
            CancellationToken.None);

    private static ReviseHostingRequestDraftCommand Revision(ScheduleSlotId id, PlatformActorId actor, string title = "Нова назва", DateTimeOffset? start = null) =>
        new(id, actor, title, start, start?.AddHours(1), start is null ? null : 12, start is null ? null : "Yin", 9000, "Опис", ClassFormat.InPerson, null, null);

    private ReviseHostingRequestDraftHandler Reviser() => new(_slots);

    private GetOwnHostingRequestDraftHandler Reader() => new(_slots);

    [Fact]
    public async Task TheAuthor_ReadsTheDraft_UndatedOrDated_WithTheStudioItNames()
    {
        var undated = await SaveDraftAsync();
        var dated = await SaveDraftAsync(Start);

        var a = await Reader().HandleAsync(new GetOwnHostingRequestDraftQuery(undated, Teacher), CancellationToken.None);
        var b = await Reader().HandleAsync(new GetOwnHostingRequestDraftQuery(dated, Teacher), CancellationToken.None);

        Assert.NotNull(a);
        Assert.Null(a.StartUtc);
        Assert.Null(a.Capacity);
        Assert.Equal(Studio, a.StudioTenantId);
        Assert.NotNull(b);
        Assert.Equal(Start, b.StartUtc);
        Assert.Equal(10, b.Capacity);
        Assert.Equal("Hatha", b.Discipline);
    }

    [Fact]
    public async Task EveryoneElse_AndEveryOtherSlot_ReadsNull()
    {
        var id = await SaveDraftAsync(Start);
        var studios = ScheduleSlot.CreateDraft(Studio, "Студійна");
        await _slots.AddAsync(studios, CancellationToken.None);
        var personal = ScheduleSlot.CreateDraft(null, "Моя", SlotOwner.Practitioner(Teacher));
        await _slots.AddAsync(personal, CancellationToken.None);

        Assert.Null(await Reader().HandleAsync(new GetOwnHostingRequestDraftQuery(id, PlatformActorId.New()), CancellationToken.None));
        Assert.Null(await Reader().HandleAsync(new GetOwnHostingRequestDraftQuery(studios.Id, Teacher), CancellationToken.None));
        Assert.Null(await Reader().HandleAsync(new GetOwnHostingRequestDraftQuery(personal.Id, Teacher), CancellationToken.None));
        Assert.Null(await Reader().HandleAsync(new GetOwnHostingRequestDraftQuery(ScheduleSlotId.New(), Teacher), CancellationToken.None));
    }

    [Fact]
    public async Task TheAuthor_SavesTheDraftAgain_InPlace()
    {
        var id = await SaveDraftAsync(Start);
        var later = Start.AddDays(2);

        await Reviser().HandleAsync(Revision(id, Teacher, "Нова назва", later), CancellationToken.None);

        var read = await Reader().HandleAsync(new GetOwnHostingRequestDraftQuery(id, Teacher), CancellationToken.None);
        Assert.NotNull(read);
        Assert.Equal("Нова назва", read.Title);
        Assert.Equal(later, read.StartUtc);
        Assert.Equal(12, read.Capacity);
        Assert.Equal(Studio, read.StudioTenantId);
        Assert.Single(await _slots.ListHostingRequestDraftsAsync(Teacher, CancellationToken.None));
    }

    [Fact]
    public async Task SavingTwice_DoesNotAddARow()
    {
        var id = await SaveDraftAsync(Start);

        await Reviser().HandleAsync(Revision(id, Teacher, "Раз", Start), CancellationToken.None);
        await Reviser().HandleAsync(Revision(id, Teacher, "Два", Start), CancellationToken.None);

        var all = await _slots.ListHostingRequestDraftsAsync(Teacher, CancellationToken.None);
        Assert.Equal("Два", Assert.Single(all).Title);
    }

    [Fact]
    public async Task SomeoneElsesDraft_ReadsAsNotFound_AndIsUntouched()
    {
        var id = await SaveDraftAsync(Start);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Reviser().HandleAsync(Revision(id, PlatformActorId.New(), "Чужа"), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal("Гостьове заняття", (await _slots.FindByIdAsync(id, CancellationToken.None))!.Title);
    }

    [Fact]
    public async Task AHalfGivenTime_IsRefused()
    {
        var id = await SaveDraftAsync(Start);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Reviser().HandleAsync(Revision(id, Teacher) with { StartUtc = Start, EndUtc = null }, CancellationToken.None));

        Assert.Equal("schedule.slot_invalid_time_range", ex.Message);
    }

    // The point of the slice: the draft she reopened is the one that is sent — one pending request, no draft left, no second one made on the way.
    [Fact]
    public async Task ReviseThenSend_FilesOneRequest_CarryingTheRevisedContent_AndConsumesTheDraft()
    {
        var id = await SaveDraftAsync(Start);
        var later = Start.AddDays(3);
        await Reviser().HandleAsync(Revision(id, Teacher, "Остаточна назва", later), CancellationToken.None);

        await new SendSlotHostingRequestFromDraftHandler(_slots, _requests, new FixedTimeProvider(Now))
            .HandleAsync(new SendSlotHostingRequestFromDraftCommand(id, Teacher), CancellationToken.None);

        var request = Assert.Single(await _requests.ListForRequesterAsync(Teacher, CancellationToken.None));
        Assert.Equal("Остаточна назва", request.Title);
        Assert.Equal(later, request.ProposedRange.StartUtc);
        Assert.Empty(await _slots.ListHostingRequestDraftsAsync(Teacher, CancellationToken.None));
    }

    [Fact]
    public async Task ADraftThatWasSent_CanNoLongerBeReadOrRevised()
    {
        var id = await SaveDraftAsync(Start);
        await new SendSlotHostingRequestFromDraftHandler(_slots, _requests, new FixedTimeProvider(Now))
            .HandleAsync(new SendSlotHostingRequestFromDraftCommand(id, Teacher), CancellationToken.None);

        Assert.Null(await Reader().HandleAsync(new GetOwnHostingRequestDraftQuery(id, Teacher), CancellationToken.None));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Reviser().HandleAsync(Revision(id, Teacher), CancellationToken.None));
        Assert.Equal("schedule.slot_not_found", ex.Message);
    }
}
