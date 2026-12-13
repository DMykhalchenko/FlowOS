// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7905 / DEC-362 B-6 — a practitioner opens their OWN draft, with no studio, and an online draft is counted against its owner's weekly quota by
// the owner's plan (the person's for a practitioner, the studio's for a studio) with the draft itself left out of the count.
public sealed class OpenPractitionerDraftTests
{
    private static readonly DateTimeOffset Monday = NextMonday(DateTimeOffset.UtcNow.AddDays(30));
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private static DateTimeOffset NextMonday(DateTimeOffset from)
    {
        var d = from.UtcDateTime.Date;
        while (d.DayOfWeek != DayOfWeek.Monday) d = d.AddDays(1);
        return new DateTimeOffset(d.AddHours(10), TimeSpan.Zero);
    }

    private static ScheduleSlot OnlineDraft(PlatformActorId owner, DateTimeOffset start) =>
        ScheduleSlot.CreateDraft(
            null, "Online", SlotOwner.Practitioner(owner), new TimeRange(start, start.AddHours(1)), 10, "Hatha",
            format: ClassFormat.Online, meetingLink: "https://zoom.us/j/123456789");

    private static OpenSlotForBookingHandler Handler(FakeScheduleSlotRepository repo, FakeProEntitlementQuery quota) =>
        new(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), quota);

    [Fact]
    public async Task ThePractitionerOpensTheirOwnVenuelessOnlineDraft_WithinTheirQuota_NamingNoStudio()
    {
        var repo = new FakeScheduleSlotRepository();
        var draft = OnlineDraft(Teacher, Monday);
        await repo.AddAsync(draft, default);
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);

        var dto = await Handler(repo, quota).HandleAsync(new OpenSlotForBookingCommand(null, draft.Id, Teacher), default);

        Assert.Equal("BookingOpen", dto.Status);
        // The subject of the quota was the PERSON, never a studio.
        Assert.Equal([Teacher], quota.ActorsAsked);
        Assert.Empty(quota.StudiosAsked);
    }

    // The draft is already in the count; opening it must not count it against itself, or a limit of one could never open its only online class.
    [Fact]
    public async Task TheDraftIsNotCountedAgainstItself()
    {
        var repo = new FakeScheduleSlotRepository();
        var draft = OnlineDraft(Teacher, Monday);
        await repo.AddAsync(draft, default);

        await Handler(repo, new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1))
            .HandleAsync(new OpenSlotForBookingCommand(null, draft.Id, Teacher), default);

        Assert.Equal(ScheduleSlotStatus.BookingOpen, draft.Status);
    }

    [Fact]
    public async Task AnotherOnlineClassThatWeek_FillsTheQuota_AndTheDraftStaysADraft()
    {
        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(OnlineDraft(Teacher, Monday.AddDays(1)), default);
        var draft = OnlineDraft(Teacher, Monday);
        await repo.AddAsync(draft, default);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo, new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1))
                .HandleAsync(new OpenSlotForBookingCommand(null, draft.Id, Teacher), default));

        Assert.Equal("platform.quota_exceeded.online_classes", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Draft, draft.Status);
    }

    [Fact]
    public async Task APractitionerWithPro_HasNoLimit()
    {
        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(OnlineDraft(Teacher, Monday.AddDays(1)), default);
        var draft = OnlineDraft(Teacher, Monday);
        await repo.AddAsync(draft, default);

        await Handler(repo, new FakeProEntitlementQuery(actorIsPro: true))
            .HandleAsync(new OpenSlotForBookingCommand(null, draft.Id, Teacher), default);

        Assert.Equal(ScheduleSlotStatus.BookingOpen, draft.Status);
    }

    [Fact]
    public async Task AStrangerAndAMissingSlot_AreTheSameRefusal_AndNothingOpens()
    {
        var repo = new FakeScheduleSlotRepository();
        var draft = OnlineDraft(Teacher, Monday);
        await repo.AddAsync(draft, default);
        var handler = Handler(repo, new FakeProEntitlementQuery(actorIsPro: true));

        var stranger = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new OpenSlotForBookingCommand(null, draft.Id, PlatformActorId.New()), default));
        var nobody = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new OpenSlotForBookingCommand(null, draft.Id), default));
        var missing = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new OpenSlotForBookingCommand(null, ScheduleSlotId.New(), Teacher), default));

        Assert.Equal("schedule.slot_not_found", stranger.Message);
        Assert.Equal("schedule.slot_not_found", nobody.Message);
        Assert.Equal("schedule.slot_not_found", missing.Message);
        Assert.Equal(ScheduleSlotStatus.Draft, draft.Status);
    }

    [Fact]
    public async Task AnInPersonVenuelessDraft_WithNoPlace_IsRefused_BeforeAnyQuotaIsAsked()
    {
        var repo = new FakeScheduleSlotRepository();
        var start = Monday;
        var draft = ScheduleSlot.CreateDraft(
            null, "Pop-up", SlotOwner.Practitioner(Teacher), new TimeRange(start, start.AddHours(1)), 10, "Hatha");
        await repo.AddAsync(draft, default);
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 0);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo, quota).HandleAsync(new OpenSlotForBookingCommand(null, draft.Id, Teacher), default));

        Assert.Equal("schedule.place_required", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Draft, draft.Status);
        Assert.Empty(quota.ActorsAsked);
    }

    // #12066 — an open class opened again is answered as it is: nothing stamped confidential, nothing saved, no second BookingOpened. The first
    // open beside it IS stamped, so a fake that never answered would not pass.
    [Fact]
    public async Task AnOpenClass_OpenedAgain_IsAnsweredAsItIs_StampsNothing_AndSavesNothing()
    {
        var repo = new FakeScheduleSlotRepository();
        var draft = OnlineDraft(Teacher, Monday);
        await repo.AddAsync(draft, default);
        var defaults = new CountingConfidentialDefaults();
        var handler = new OpenSlotForBookingHandler(
            repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1),
            confidentialDefaults: defaults);

        await handler.HandleAsync(new OpenSlotForBookingCommand(null, draft.Id, Teacher), default);
        Assert.Equal(1, defaults.Asked);
        Assert.True(draft.ConfidentialByDefault);
        draft.ClearDomainEvents();
        var saves = repo.SaveCount;

        var dto = await handler.HandleAsync(new OpenSlotForBookingCommand(null, draft.Id, Teacher), default);

        Assert.Equal("BookingOpen", dto.Status);
        Assert.Equal(1, defaults.Asked);
        Assert.Equal(saves, repo.SaveCount);
        Assert.Empty(draft.DomainEvents);
    }

    private sealed class CountingConfidentialDefaults : IConfidentialClassDefaults
    {
        public int Asked { get; private set; }

        public Task<bool> ForClassAsync(string? discipline, IReadOnlyList<string> classAudiences, Guid leaderActorId, CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(true);
        }
    }
}
