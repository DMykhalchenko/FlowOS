// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #8265 — what «Календар» reads for the author of a request (board MyRequestsCalendar, DEC-373): the requests still pending and the unsent drafts, dated drafts apart from undated
// ones. Only the author sees them: a draft has no tenant, so the actor is the whole scope.
public sealed class GetMyHostingRequestsHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow.AddMinutes(5);
    private static readonly DateTimeOffset Start = Now.AddDays(1);

    private readonly FakeScheduleSlotRepository _slots = new();
    private readonly FakeSlotHostingRequestRepository _requests = new();

    private async Task<ScheduleSlotId> SaveDraftAsync(string title, DateTimeOffset? start, PlatformActorId? by = null)
        => await new CreateScheduleSlotDraftHandler(_slots, new FakeHallRepository()).HandleAsync(
            new CreateScheduleSlotDraftCommand(
                null, title, by ?? Teacher, start, start?.AddHours(1), 10, "Hatha", null, Organizer: SlotOrganizer.HostStudio(Studio)),
            CancellationToken.None);

    private Task<MyHostingRequestsDto> ReadAsync(PlatformActorId actor)
        => new GetMyHostingRequestsHandler(_requests, _slots).HandleAsync(new GetMyHostingRequestsQuery(actor), CancellationToken.None);

    [Fact]
    public async Task TheAuthor_ReadsTheDraft_WithItsStudioAndItsSavedInstant()
    {
        var id = await SaveDraftAsync("Йога для спини", Start);

        var mine = await ReadAsync(Teacher);

        var draft = Assert.Single(mine.DatedDrafts);
        Assert.Equal(id, draft.Id);
        Assert.Equal(Studio, draft.StudioTenantId);
        Assert.Equal(Start, draft.StartUtc);
        Assert.True(draft.UpdatedAt <= DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task AnotherTeacher_DoesNotSeeTheDraft()
    {
        await SaveDraftAsync("Йога для спини", Start);
        await SaveDraftAsync("Без дати", null);

        var other = await ReadAsync(PlatformActorId.New());

        Assert.Empty(other.DatedDrafts);
        Assert.Empty(other.UndatedDrafts);
        Assert.Empty(other.Pending);
    }

    [Fact]
    public async Task TheStudioOwnerTheRequestIsAddressedTo_DoesNotSeeTheDraft_ThroughThisReader()
    {
        var studioOwner = PlatformActorId.New();
        await SaveDraftAsync("Йога для спини", Start);
        await SaveDraftAsync("Без дати", null);

        var theirs = await ReadAsync(studioOwner);

        Assert.Empty(theirs.DatedDrafts);
        Assert.Empty(theirs.UndatedDrafts);
        // Nor through the studio's own tenant: a draft has none, so the studio's reads cannot reach it.
        Assert.Empty(await _slots.GetByTenantAsync(Studio, 0, 50, CancellationToken.None));
    }

    [Fact]
    public async Task ASentRequest_IsPendingForItsAuthor_NotADraft_AndTheStudioSeesItOnItsOwnScreenNotThroughThisReader()
    {
        var id = await SaveDraftAsync("Йога для спини", Start);
        await new SendSlotHostingRequestFromDraftHandler(_slots, _requests, new FixedTimeProvider(Now)).HandleAsync(
            new SendSlotHostingRequestFromDraftCommand(id, Teacher), CancellationToken.None);

        var mine = await ReadAsync(Teacher);
        Assert.Empty(mine.DatedDrafts);
        var pending = Assert.Single(mine.Pending);
        Assert.Equal(Studio, pending.StudioTenantId);
        // #8518 — what the author's own sheet draws (board HostingRequestAuthor) travels with the row: the seats, the price and the format of the class she asked for, and its end.
        Assert.Equal(10, pending.Seats);
        Assert.Null(pending.PriceKopecks);
        Assert.Equal(Start.AddHours(1), pending.EndUtc);

        Assert.Single(await _requests.ListForStudioAsync(Studio, CancellationToken.None));
        var studioOwner = await ReadAsync(PlatformActorId.New());
        Assert.Empty(studioOwner.Pending);
    }

    [Fact]
    public async Task ADraftWithoutADate_IsReturnedApartFromTheDatedOnes_NewestSavedFirst()
    {
        await SaveDraftAsync("Датована", Start);
        await SaveDraftAsync("Стара без дати", null);
        await Task.Delay(20);
        await SaveDraftAsync("Свіжа без дати", null);

        var mine = await ReadAsync(Teacher);

        Assert.Equal(["Датована"], mine.DatedDrafts.Select(d => d.Title));
        Assert.Equal(["Свіжа без дати", "Стара без дати"], mine.UndatedDrafts.Select(d => d.Title));
        Assert.All(mine.UndatedDrafts, d => Assert.Null(d.StartUtc));
    }
}
