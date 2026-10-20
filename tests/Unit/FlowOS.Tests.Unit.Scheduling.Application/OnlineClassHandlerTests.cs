using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #6978 / DEC-163 — creating, editing and repairing an online class, and (#7341, DEC-222) the weekly quota on creating one, which Pro lifts.
public sealed class OnlineClassHandlerTests
{
    private const string Room = "https://zoom.us/j/123456789?room=main";
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddHours(3);
    private static readonly DateTimeOffset End = Start.AddHours(1);

    private static CreateScheduleSlotHandler Create(
        FakeScheduleSlotRepository repo, FakeProEntitlementQuery? pro, FakeHallRepository? halls = null) =>
        new(repo, halls ?? new FakeHallRepository(), new FakeDisciplineTaxonomyReader(),
            new FakeLeasedHostGrantRepository(), pro);

    private static CreateScheduleSlotCommand OnlineCommand(
        TenantId? tenant = null, PlatformActorId? actor = null, StudioInstructorId? instructor = null,
        DateTimeOffset? start = null, HallId? hall = null) =>
        new(tenant, "Yoga online", start ?? Start, (start ?? Start).AddHours(1), 12, "Hatha",
            HallId: hall, InstructorId: instructor, CreatedByActorId: actor,
            Format: ClassFormat.Online, MeetingLink: Room);

    [Fact]
    public async Task CreateOnline_ForProStudio_PersistsWithoutResolvingAnySpace()
    {
        var repo = new FakeScheduleSlotRepository();
        var pro = new FakeProEntitlementQuery(studioIsPro: true);

        // No hall is seeded: an in-person create would throw schedule.studio_has_no_space.
        var dto = await Create(repo, pro).HandleAsync(OnlineCommand(Studio), CancellationToken.None);

        Assert.Equal("Online", dto.Format);
        Assert.Null(dto.HallId);
        Assert.Equal(Studio.Value, dto.TenantId);
        var stored = await repo.FindAsync(new ScheduleSlotId(dto.Id), Studio, CancellationToken.None);
        Assert.Equal(Room, stored!.MeetingLink!.Value.Value);
        Assert.Equal(SlotOwner.Studio(Studio), stored.Owner);
    }

    [Fact]
    public async Task CreateOnline_ForStudioWithoutPro_IsRefusedAndNothingIsPersisted()
    {
        var repo = new FakeScheduleSlotRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(repo, new FakeProEntitlementQuery(studioIsPro: false)).HandleAsync(OnlineCommand(Studio), CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.online_classes", ex.Message);
        Assert.Empty(await repo.GetByTenantAsync(Studio, 0, 10, CancellationToken.None));
    }

    [Fact]
    public async Task CreateOnline_WithNoEntitlementQuery_FailsClosed()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(new FakeScheduleSlotRepository(), pro: null).HandleAsync(OnlineCommand(Studio), CancellationToken.None));

        Assert.Equal("platform.pro_required", ex.Message);
    }

    [Fact]
    public async Task CreateOnline_GateSubjectIsTheOwner_NotTheCaller()
    {
        var actor = PlatformActorId.New();
        var pro = new FakeProEntitlementQuery(studioIsPro: true, actorIsPro: false);

        // A studio's slot created by an actor who is not Pro: the STUDIO's Pro decides, and the actor's is never asked.
        await Create(new FakeScheduleSlotRepository(), pro).HandleAsync(OnlineCommand(Studio, actor), CancellationToken.None);

        Assert.Equal([Studio], pro.StudiosAsked);
        Assert.Empty(pro.ActorsAsked);
    }

    [Fact]
    public async Task CreateOnline_ForIndependentPractitioner_IsGatedOnThePractitionersPro()
    {
        var actor = PlatformActorId.New();
        var repo = new FakeScheduleSlotRepository();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(repo, new FakeProEntitlementQuery(studioIsPro: true, actorIsPro: false))
                .HandleAsync(OnlineCommand(actor: actor), CancellationToken.None));
        var dto = await Create(repo, new FakeProEntitlementQuery(actorIsPro: true))
            .HandleAsync(OnlineCommand(actor: actor), CancellationToken.None);

        Assert.Equal("platform.quota_exceeded.online_classes", refused.Message);
        Assert.Null(dto.TenantId);
        var stored = await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None);
        Assert.Equal(SlotOwner.Practitioner(actor), stored!.Owner);
    }

    [Fact]
    public async Task CreateOnline_WithNeitherStudioNorActor_NamesTheMissingOwner()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(new FakeScheduleSlotRepository(), new FakeProEntitlementQuery(true, true))
                .HandleAsync(OnlineCommand(), CancellationToken.None));

        Assert.Equal("schedule.slot_owner_required", ex.Message);
    }

    // #7308 / DEC-196 — Hybrid contains online, so it is gated by Pro like Online, and it still resolves the studio's space.
    [Fact]
    public async Task CreateHybrid_ForStudioWithoutPro_IsRefusedByTheOnlineGate()
    {
        var halls = new FakeHallRepository();
        await halls.AddAsync(Hall.Create(Studio, "Main", 30), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(new FakeScheduleSlotRepository(), new FakeProEntitlementQuery(studioIsPro: false), halls).HandleAsync(
                new CreateScheduleSlotCommand(Studio, "Yoga", Start, End, 10, "Hatha", Format: ClassFormat.Hybrid, MeetingLink: Room),
                CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.online_classes", ex.Message);
    }

    [Fact]
    public async Task CreateHybrid_ForProStudio_KeepsTheStudiosSpaceAndTheLink()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Studio, "Main", 30);
        await halls.AddAsync(hall, CancellationToken.None);

        var dto = await Create(repo, new FakeProEntitlementQuery(studioIsPro: true), halls).HandleAsync(
            new CreateScheduleSlotCommand(Studio, "Yoga", Start, End, 10, "Hatha", Format: ClassFormat.Hybrid, MeetingLink: Room),
            CancellationToken.None);

        Assert.Equal("Hybrid", dto.Format);
        Assert.Equal(hall.Id.Value, dto.HallId);
        var stored = await repo.FindAsync(new ScheduleSlotId(dto.Id), Studio, CancellationToken.None);
        Assert.Equal(Room, stored!.MeetingLink!.Value.Value);
    }

    [Fact]
    public async Task CreateHybrid_WithoutALink_IsRefusedByTheDomain()
    {
        var halls = new FakeHallRepository();
        await halls.AddAsync(Hall.Create(Studio, "Main", 30), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(new FakeScheduleSlotRepository(), new FakeProEntitlementQuery(studioIsPro: true), halls).HandleAsync(
                new CreateScheduleSlotCommand(Studio, "Yoga", Start, End, 10, "Hatha", Format: ClassFormat.Hybrid), CancellationToken.None));

        Assert.Equal("schedule.online_link_required", ex.Message);
    }

    [Fact]
    public async Task CreateInPerson_NeverConsultsTheEntitlementQuery()
    {
        var pro = new FakeProEntitlementQuery();
        var halls = new FakeHallRepository();
        await halls.AddAsync(Hall.Create(Studio, "Main", 30), CancellationToken.None);

        await Create(new FakeScheduleSlotRepository(), pro, halls).HandleAsync(
            new CreateScheduleSlotCommand(Studio, "Yoga", Start, End, 10, "Hatha"), CancellationToken.None);

        Assert.Empty(pro.StudiosAsked);
        Assert.Empty(pro.ActorsAsked);
    }

    [Fact]
    public async Task CreateOnline_NamingAHall_IsRefusedNotSilentlyDropped()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(new FakeScheduleSlotRepository(), new FakeProEntitlementQuery(studioIsPro: true))
                .HandleAsync(OnlineCommand(Studio, hall: HallId.New()), CancellationToken.None));

        Assert.Equal("schedule.online_class_has_no_venue", ex.Message);
    }

    [Fact]
    public async Task CreateOnline_WithoutALink_IsRefusedByTheDomain()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(new FakeScheduleSlotRepository(), new FakeProEntitlementQuery(studioIsPro: true)).HandleAsync(
                OnlineCommand(Studio) with { MeetingLink = null }, CancellationToken.None));

        Assert.Equal("schedule.online_link_required", ex.Message);
    }

    [Fact]
    public async Task CreateOnline_TwoOverlappingClassesOfOneStudio_DoNotClashOnTheMissingHall()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = Create(repo, new FakeProEntitlementQuery(studioIsPro: true));

        await handler.HandleAsync(OnlineCommand(Studio), CancellationToken.None);
        await handler.HandleAsync(OnlineCommand(Studio), CancellationToken.None);

        Assert.Equal(2, await repo.CountByTenantAsync(Studio, CancellationToken.None));
    }

    [Fact]
    public async Task CreateOnline_SameInstructorOverlapping_IsRefusedAsAnInstructorClash()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = Create(repo, new FakeProEntitlementQuery(studioIsPro: true));
        var instructor = StudioInstructorId.New();

        await handler.HandleAsync(OnlineCommand(Studio, instructor: instructor), CancellationToken.None);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(OnlineCommand(Studio, instructor: instructor), CancellationToken.None));

        Assert.Equal("schedule.instructor_unavailable", ex.Message);
    }

    // ── UpdateScheduleSlotHandler ─────────────────────────────────────────

    private static async Task<(FakeScheduleSlotRepository Repo, ScheduleSlot Slot)> OnlineSlotAsync()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Studio, "Yoga online", new(Start, End), 12, "Hatha", null,
            format: ClassFormat.Online, meetingLink: Room);
        await repo.AddAsync(slot, CancellationToken.None);
        return (repo, slot);
    }

    private static UpdateScheduleSlotHandler Update(FakeScheduleSlotRepository repo, TimeProvider? clock = null) =>
        new(repo, new FakeHallRepository(), new FakeStudioInstructorRepository(),
            new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader(), clock);

    [Fact]
    public async Task UpdateOnline_ResubmittingFormatAndLinkUnchanged_IsANoOpForTheLink()
    {
        var (repo, slot) = await OnlineSlotAsync();
        slot.ClearDomainEvents();

        await Update(repo).HandleAsync(
            new UpdateScheduleSlotCommand(Studio, slot.Id, "Renamed", Start, End, 12, "Hatha",
                Format: ClassFormat.Online, MeetingLink: Room), CancellationToken.None);

        Assert.Equal("Renamed", slot.Title);
        Assert.Empty(slot.DomainEvents.OfType<SlotMeetingLinkChanged>());
    }

    [Fact]
    public async Task UpdateOnline_ASameLinkOnAnEndedClass_StillSavesATypoFix()
    {
        var (repo, slot) = await OnlineSlotAsync();
        var afterTheEnd = new FixedTimeProvider(End.AddHours(1));

        await Update(repo, afterTheEnd).HandleAsync(
            new UpdateScheduleSlotCommand(Studio, slot.Id, "Typo fixed", Start, End, 12, "Hatha",
                Format: ClassFormat.Online, MeetingLink: Room), CancellationToken.None);

        Assert.Equal("Typo fixed", slot.Title);
    }

    [Fact]
    public async Task UpdateOnline_ANewLink_ReplacesItAndRaisesTheLinkLessEvent()
    {
        var (repo, slot) = await OnlineSlotAsync();
        slot.ClearDomainEvents();

        await Update(repo).HandleAsync(
            new UpdateScheduleSlotCommand(Studio, slot.Id, "Yoga online", Start, End, 12, "Hatha",
                MeetingLink: "https://meet.google.com/new-room-xyz"), CancellationToken.None);

        Assert.Equal("https://meet.google.com/new-room-xyz", slot.MeetingLink!.Value.Value);
        Assert.Single(slot.DomainEvents.OfType<SlotMeetingLinkChanged>());
    }

    [Fact]
    public async Task Update_ADifferentFormat_IsRefusedAsLocked()
    {
        var (repo, slot) = await OnlineSlotAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Update(repo).HandleAsync(
                new UpdateScheduleSlotCommand(Studio, slot.Id, "Yoga online", Start, End, 12, "Hatha",
                    Format: ClassFormat.InPerson), CancellationToken.None));

        Assert.Equal("schedule.format_locked", ex.Message);
        Assert.Equal(ClassFormat.Online, slot.Format);
    }

    [Fact]
    public async Task UpdateOnline_NamingAHall_IsRefused()
    {
        var (repo, slot) = await OnlineSlotAsync();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Studio, "Main", 30);
        await halls.AddAsync(hall, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(),
            new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new UpdateScheduleSlotCommand(Studio, slot.Id, "Yoga online", Start, End, 12, "Hatha", HallId: hall.Id),
                CancellationToken.None));

        Assert.Equal("schedule.online_class_has_no_venue", ex.Message);
    }

    // ── SetSlotMeetingLinkHandler ─────────────────────────────────────────

    [Fact]
    public async Task SetLink_ByTheStudio_Repairs_EvenWhenTheStudioIsNoLongerPro()
    {
        var (repo, slot) = await OnlineSlotAsync();

        var dto = await new SetSlotMeetingLinkHandler(repo).HandleAsync(
            new SetSlotMeetingLinkCommand(Studio, slot.Id, "https://meet.google.com/repaired-room"), CancellationToken.None);

        Assert.Equal("Online", dto.Format);
        Assert.Equal("https://meet.google.com/repaired-room", slot.MeetingLink!.Value.Value);
    }

    [Fact]
    public async Task SetLink_ForAnotherStudiosSlot_LooksLikeNoSuchSlot()
    {
        var (repo, slot) = await OnlineSlotAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetSlotMeetingLinkHandler(repo).HandleAsync(
                new SetSlotMeetingLinkCommand(TenantId.New(), slot.Id, "https://meet.google.com/other-room"), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(Room, slot.MeetingLink!.Value.Value);
    }

    [Fact]
    public async Task SetLink_OnAVenuelessSlot_RequiresItsPractitionerOwner()
    {
        var owner = PlatformActorId.New();
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(null, "1:1 online", new(Start, End), 1, "Hatha", null,
            eventType: ScheduleEventType.Individual, ownedBy: SlotOwner.Practitioner(owner),
            format: ClassFormat.Online, meetingLink: Room);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new SetSlotMeetingLinkHandler(repo);

        foreach (var stranger in new PlatformActorId?[] { null, PlatformActorId.New() })
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.HandleAsync(new SetSlotMeetingLinkCommand(null, slot.Id, "https://meet.google.com/x-room-yz", stranger), CancellationToken.None));
            Assert.Equal("schedule.slot_not_found", ex.Message);
        }

        await handler.HandleAsync(
            new SetSlotMeetingLinkCommand(null, slot.Id, "https://meet.google.com/x-room-yz", owner), CancellationToken.None);
        Assert.Equal("https://meet.google.com/x-room-yz", slot.MeetingLink!.Value.Value);
    }

    [Fact]
    public async Task SetLink_AfterTheClassEnded_IsRefused()
    {
        var (repo, slot) = await OnlineSlotAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetSlotMeetingLinkHandler(repo, new FixedTimeProvider(End.AddMinutes(1))).HandleAsync(
                new SetSlotMeetingLinkCommand(Studio, slot.Id, "https://meet.google.com/late-room"), CancellationToken.None));

        Assert.Equal("schedule.slot_already_ended", ex.Message);
    }

    // ---- online series (DEC-163 slice 5) --------------------------------------------------------------

    private static CreateSlotSeriesHandler CreateSeries(FakeScheduleSlotRepository repo, FakeProEntitlementQuery? pro) =>
        new(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), pro);

    private static CreateSlotSeriesCommand OnlineSeries(
        TenantId? tenant = null, PlatformActorId? actor = null, HallId? hall = null, string? link = Room) =>
        new(tenant, "Yoga online", Start, End, 12, RecurrenceFrequency.Weekly, "Hatha",
            OccurrenceCount: 3, HallId: hall, CreatedByActorId: actor,
            Format: ClassFormat.Online, MeetingLink: link);

    [Fact]
    public async Task CreateOnlineSeries_ForProStudio_EveryOccurrenceIsOnlineWithTheLinkAndNoSpace()
    {
        var repo = new FakeScheduleSlotRepository();

        // No hall is seeded: an in-person series would throw schedule.studio_has_no_space.
        var dtos = await CreateSeries(repo, new FakeProEntitlementQuery(studioIsPro: true))
            .HandleAsync(OnlineSeries(Studio), CancellationToken.None);

        Assert.Equal(3, dtos.Count);
        Assert.All(dtos, d =>
        {
            Assert.Equal("Online", d.Format);
            Assert.Null(d.HallId);
        });
        foreach (var dto in dtos)
        {
            var stored = await repo.FindAsync(new ScheduleSlotId(dto.Id), Studio, CancellationToken.None);
            Assert.Equal(Room, stored!.MeetingLink!.Value.Value);
            Assert.Equal(SlotOwner.Studio(Studio), stored.Owner);
        }
    }

    [Fact]
    public async Task CreateOnlineSeries_ForStudioWithoutPro_IsRefusedAndNothingIsPersisted()
    {
        var repo = new FakeScheduleSlotRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateSeries(repo, new FakeProEntitlementQuery(studioIsPro: false))
                .HandleAsync(OnlineSeries(Studio), CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.online_classes", ex.Message);
        Assert.Empty(await repo.GetByTenantAsync(Studio, 0, 10, CancellationToken.None));
    }

    [Fact]
    public async Task CreateOnlineSeries_WithNoEntitlementQuery_FailsClosed()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateSeries(new FakeScheduleSlotRepository(), pro: null)
                .HandleAsync(OnlineSeries(Studio), CancellationToken.None));

        Assert.Equal("platform.pro_required", ex.Message);
    }

    [Fact]
    public async Task CreateOnlineSeries_GateSubjectIsTheOwner_NotTheCaller()
    {
        var actor = PlatformActorId.New();
        var pro = new FakeProEntitlementQuery(studioIsPro: true, actorIsPro: false);

        // A venue-less series is the practitioner's own: the studio's Pro does not stand in for theirs.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateSeries(new FakeScheduleSlotRepository(), pro)
                .HandleAsync(OnlineSeries(tenant: null, actor: actor), CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.online_classes", ex.Message);
        Assert.Equal([actor], pro.ActorsAsked);
        Assert.Empty(pro.StudiosAsked);
    }

    [Fact]
    public async Task CreateOnlineSeries_NamingAHall_IsRefusedNotSilentlyDropped()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateSeries(new FakeScheduleSlotRepository(), new FakeProEntitlementQuery(studioIsPro: true))
                .HandleAsync(OnlineSeries(Studio, hall: HallId.New()), CancellationToken.None));

        Assert.Equal("schedule.online_class_has_no_venue", ex.Message);
    }

    [Fact]
    public async Task CreateOnlineSeries_WithoutALink_IsRefusedByTheDomain()
    {
        var repo = new FakeScheduleSlotRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateSeries(repo, new FakeProEntitlementQuery(studioIsPro: true))
                .HandleAsync(OnlineSeries(Studio, link: null), CancellationToken.None));

        Assert.Equal("schedule.online_link_required", ex.Message);
        Assert.Empty(await repo.GetByTenantAsync(Studio, 0, 10, CancellationToken.None));
    }

    [Fact]
    public async Task CreateInPersonSeries_NeverConsultsTheEntitlementQuery()
    {
        var halls = new FakeHallRepository();
        await halls.AddAsync(Hall.Create(Studio, "Main", 20), CancellationToken.None);
        var pro = new FakeProEntitlementQuery();

        await new CreateSlotSeriesHandler(new FakeScheduleSlotRepository(), halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), pro)
            .HandleAsync(new CreateSlotSeriesCommand(Studio, "Yoga", Start, End, 12, RecurrenceFrequency.Weekly, "Hatha", OccurrenceCount: 2), CancellationToken.None);

        Assert.Empty(pro.StudiosAsked);
        Assert.Empty(pro.ActorsAsked);
    }
}
