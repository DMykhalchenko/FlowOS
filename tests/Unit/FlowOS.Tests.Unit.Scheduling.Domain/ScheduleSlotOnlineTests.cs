using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using System.Text.Json;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

public sealed class ScheduleSlotOnlineTests
{
    private const string Room = "https://zoom.us/j/123456789?room=main";

    private static TimeRange Range() =>
        new(DateTimeOffset.UtcNow.AddHours(5), DateTimeOffset.UtcNow.AddHours(6));

    private static ScheduleSlot Online(TenantId? tenant = null, string link = Room) =>
        ScheduleSlot.Create(tenant ?? TenantId.New(), "Yoga online", Range(), 12, "Hatha", hallId: null,
            format: ClassFormat.Online, meetingLink: link);

    [Fact]
    public void Create_Online_HasLinkAndNoVenue()
    {
        var tenant = TenantId.New();

        var slot = Online(tenant);

        Assert.Equal(ClassFormat.Online, slot.Format);
        Assert.Equal(Room, slot.MeetingLink!.Value.Value);
        Assert.Null(slot.HallId);
        Assert.Equal(tenant, slot.TenantId);
    }

    [Fact]
    public void Create_Online_PracticionerWithoutStudio_Succeeds()
    {
        var actor = PlatformActorId.New();

        var slot = ScheduleSlot.Create(null, "1:1 online", Range(), 12, "Hatha", hallId: null,
            ownedBy: SlotOwner.Practitioner(actor), format: ClassFormat.Online, meetingLink: Room);

        Assert.Null(slot.TenantId);
        Assert.Equal(ClassFormat.Online, slot.Format);
    }

    [Fact]
    public void Create_Online_WithoutLink_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Yoga", Range(), 12, "Hatha", null, format: ClassFormat.Online));

        Assert.Equal("schedule.online_link_required", ex.Message);
    }

    [Fact]
    public void Create_InPerson_WithLink_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Yoga", Range(), 12, "Hatha", HallId.New(), meetingLink: Room));

        Assert.Equal("schedule.meeting_link_requires_online", ex.Message);
    }

    [Fact]
    public void Create_Online_WithHall_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Yoga", Range(), 12, "Hatha", HallId.New(),
                format: ClassFormat.Online, meetingLink: Room));

        Assert.Equal("schedule.online_class_has_no_venue", ex.Message);
    }

    [Fact]
    public void Create_Online_WithAddressOrGeoPoint_Throws()
    {
        var withAddress = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Yoga", Range(), 12, "Hatha", null, location: "Khreshchatyk 1",
                format: ClassFormat.Online, meetingLink: Room));
        var withGeo = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Yoga", Range(), 12, "Hatha", null,
                geoLocation: GeoCoordinates.Create(50.45, 30.52), format: ClassFormat.Online, meetingLink: Room));

        Assert.Equal("schedule.online_class_has_no_venue", withAddress.Message);
        Assert.Equal("schedule.online_class_has_no_venue", withGeo.Message);
    }

    [Fact]
    public void Create_Online_RejectsInternalLink()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Online(link: "https://10.0.0.1/room"));

        Assert.Equal("schedule.meeting_link_invalid", ex.Message);
    }

    [Fact]
    public void Create_Online_StillEnforcesCapacity()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Yoga", Range(), 0, "Hatha", null,
                format: ClassFormat.Online, meetingLink: Room));

        Assert.Equal("schedule.capacity_invalid", ex.Message);
    }

    [Fact]
    public void Create_Online_RaisesCreatedWithFormatAndNeverTheLink()
    {
        var slot = Online();

        var created = Assert.Single(slot.DomainEvents.OfType<ScheduleCreated>());
        Assert.Equal(ClassFormat.Online, created.Format);
        Assert.DoesNotContain("zoom.us", JsonSerializer.Serialize(created));
        Assert.All(slot.DomainEvents, e => Assert.DoesNotContain("zoom.us", JsonSerializer.Serialize(e, e.GetType())));
    }

    [Fact]
    public void ClassFormat_OnTheOutboxWire_KeepsItsOrdinals()
    {
        Assert.Equal(0, (int)ClassFormat.InPerson);
        Assert.Equal(1, (int)ClassFormat.Online);
    }

    [Fact]
    public void ScheduleCreated_FromBeforeFormatExisted_DeserialisesAsInPerson()
    {
        var slot = Online();
        var created = slot.DomainEvents.OfType<ScheduleCreated>().Single();
        var legacy = JsonSerializer.Serialize(created);
        legacy = System.Text.RegularExpressions.Regex.Replace(legacy, ",\"Format\":\\d+", string.Empty);

        var read = JsonSerializer.Deserialize<ScheduleCreated>(legacy)!;

        Assert.Equal(ClassFormat.InPerson, read.Format);
    }

    [Fact]
    public void UpdateDetails_OnOnlineClass_RefusesAHall()
    {
        var slot = Online();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("Yoga online", "Hatha", HallId.New(), 12, null, null));

        Assert.Equal("schedule.online_class_has_no_venue", ex.Message);
    }

    [Fact]
    public void UpdateDetails_OnOnlineClass_KeepsFormatAndLink()
    {
        var slot = Online();

        slot.UpdateDetails("Renamed", "Hatha", null, 8, null, null);

        Assert.Equal(ClassFormat.Online, slot.Format);
        Assert.Equal(Room, slot.MeetingLink!.Value.Value);
        Assert.Equal(ClassFormat.Online, slot.DomainEvents.OfType<ScheduleUpdated>().Single().Format);
    }

    [Fact]
    public void EnsureFormatUnchanged_RefusesADifferentFormat()
    {
        var slot = Online();

        slot.EnsureFormatUnchanged(ClassFormat.Online);
        var ex = Assert.Throws<InvalidOperationException>(() => slot.EnsureFormatUnchanged(ClassFormat.InPerson));

        Assert.Equal("schedule.format_locked", ex.Message);
    }

    [Fact]
    public void SetMeetingLink_ReplacesLinkAndRaisesEventWithoutIt()
    {
        var slot = Online();
        slot.ClearDomainEvents();

        slot.SetMeetingLink("https://meet.google.com/new-room-xyz", DateTimeOffset.UtcNow);

        Assert.Equal("https://meet.google.com/new-room-xyz", slot.MeetingLink!.Value.Value);
        var changed = Assert.Single(slot.DomainEvents.OfType<SlotMeetingLinkChanged>());
        Assert.DoesNotContain("meet.google.com", JsonSerializer.Serialize(changed));
    }

    [Fact]
    public void SetMeetingLink_WithTheSameLink_IsSilent()
    {
        var slot = Online();
        slot.ClearDomainEvents();

        slot.SetMeetingLink(Room, DateTimeOffset.UtcNow);

        Assert.Empty(slot.DomainEvents);
    }

    [Fact]
    public void SetMeetingLink_IsAllowedAfterTheStart_ButNotAfterTheEnd()
    {
        var slot = Online();
        var midClass = slot.ScheduledRange.StartUtc.AddMinutes(10);

        slot.SetMeetingLink("https://meet.google.com/repaired-room", midClass);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.SetMeetingLink("https://meet.google.com/too-late-room", slot.ScheduledRange.EndUtc));
        Assert.Equal("schedule.slot_already_ended", ex.Message);
    }

    [Fact]
    public void SetMeetingLink_OnCancelledClass_Throws()
    {
        var slot = Online();
        slot.Cancel("host_ill", DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.SetMeetingLink("https://meet.google.com/other-room", DateTimeOffset.UtcNow));

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    [Fact]
    public void SetMeetingLink_OnInPersonClass_Throws()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Yoga", Range(), 12, "Hatha", HallId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => slot.SetMeetingLink(Room, DateTimeOffset.UtcNow));

        Assert.Equal("schedule.meeting_link_requires_online", ex.Message);
    }

    [Fact]
    public void TryRevealMeetingLink_OpensOnlyInsideTheJoinWindow()
    {
        var slot = Online();
        var start = slot.ScheduledRange.StartUtc;
        var end = slot.ScheduledRange.EndUtc;

        Assert.False(slot.TryRevealMeetingLink(start - ScheduleSlot.MeetingLinkUnlockLead - TimeSpan.FromSeconds(1), out _));
        Assert.True(slot.TryRevealMeetingLink(start - ScheduleSlot.MeetingLinkUnlockLead, out var early));
        Assert.Equal(Room, early.Value);
        Assert.True(slot.TryRevealMeetingLink(start.AddMinutes(10), out _));
        Assert.True(slot.TryRevealMeetingLink(end + ScheduleSlot.MeetingLinkGrace - TimeSpan.FromSeconds(1), out _));
        Assert.False(slot.TryRevealMeetingLink(end + ScheduleSlot.MeetingLinkGrace, out _));
    }

    [Fact]
    public void TryRevealMeetingLink_NeverRevealsForCancelledOrInPersonClass()
    {
        var cancelled = Online();
        cancelled.Cancel("host_ill", DateTimeOffset.UtcNow);
        var inPerson = ScheduleSlot.Create(TenantId.New(), "Yoga", Range(), 12, "Hatha", HallId.New());

        Assert.False(cancelled.TryRevealMeetingLink(cancelled.ScheduledRange.StartUtc, out _));
        Assert.False(inPerson.TryRevealMeetingLink(inPerson.ScheduledRange.StartUtc, out _));
    }

    [Fact]
    public void Create_DefaultsToInPersonWithNoLink()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Yoga", Range(), 12, "Hatha", HallId.New());

        Assert.Equal(ClassFormat.InPerson, slot.Format);
        Assert.Null(slot.MeetingLink);
    }
    // ── #7308 / DEC-196 — Hybrid: a place AND a room link ──────

    private static ScheduleSlot Hybrid(HallId? hall, string? link = Room, string? location = null) =>
        ScheduleSlot.Create(TenantId.New(), "Yoga hybrid", Range(), 12, "Hatha", hall,
            format: ClassFormat.Hybrid, meetingLink: link, location: location);

    [Fact]
    public void Create_Hybrid_KeepsItsHallAndItsLink()
    {
        var hall = HallId.New();

        var slot = Hybrid(hall);

        Assert.Equal(ClassFormat.Hybrid, slot.Format);
        Assert.Equal(hall, slot.HallId);
        Assert.Equal(Room, slot.MeetingLink!.Value.Value);
    }

    [Fact]
    public void Create_Hybrid_WithoutLink_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Hybrid(HallId.New(), link: null));

        Assert.Equal("schedule.online_link_required", ex.Message);
    }

    [Fact]
    public void Create_Hybrid_WithoutAHallOrAddress_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Hybrid(hall: null));

        Assert.Equal("schedule.hybrid_class_requires_place", ex.Message);
    }

    [Fact]
    public void Create_Hybrid_WithATypedAddressInsteadOfAHall_Succeeds()
    {
        var slot = ScheduleSlot.Create(null, "Yoga hybrid", Range(), 12, "Hatha", hallId: null,
            ownedBy: SlotOwner.Practitioner(PlatformActorId.New()), format: ClassFormat.Hybrid, meetingLink: Room, location: "вул. Хрещатик 1");

        Assert.Equal(ClassFormat.Hybrid, slot.Format);
        Assert.Null(slot.HallId);
    }

    [Fact]
    public void Hybrid_Event_CarriesTheFormatButNeverTheLink()
    {
        var slot = Hybrid(HallId.New());

        var json = JsonSerializer.Serialize(Assert.IsType<ScheduleCreated>(Assert.Single(slot.DomainEvents)));

        Assert.DoesNotContain(Room, json);
        Assert.Contains("\"Format\":2", json);
    }

    [Fact]
    public void Hybrid_UpdateDetails_MayKeepOrChangeItsHall()
    {
        var slot = Hybrid(HallId.New());

        slot.UpdateDetails("Yoga", "Hatha", HallId.New(), 12, null, null);

        Assert.NotNull(slot.HallId);
    }

    [Fact]
    public void Hybrid_DraftWithoutAPlace_CannotBeOpened()
    {
        var draft = ScheduleSlot.CreateDraft(TenantId.New(), "Yoga hybrid", timeRange: Range(), capacity: 12, discipline: "Hatha",
            format: ClassFormat.Hybrid, meetingLink: Room);

        var ex = Assert.Throws<InvalidOperationException>(() => draft.OpenBooking());

        Assert.Equal("schedule.hybrid_class_requires_place", ex.Message);
    }

    [Fact]
    public void Hybrid_SetMeetingLink_Works_AndTheFormatStaysLocked()
    {
        var slot = Hybrid(HallId.New());

        slot.SetMeetingLink("https://meet.google.com/abc-defg-hij", DateTimeOffset.UtcNow);

        Assert.Equal("https://meet.google.com/abc-defg-hij", slot.MeetingLink!.Value.Value);
        Assert.Throws<InvalidOperationException>(() => slot.EnsureFormatUnchanged(ClassFormat.Online));
    }

    [Theory]
    [InlineData(ClassFormat.InPerson, false, true)]
    [InlineData(ClassFormat.Online, true, false)]
    [InlineData(ClassFormat.Hybrid, true, true)]
    public void ClassFormat_AnswersWhetherItHasAnOnlinePartAndAPlace(ClassFormat format, bool online, bool place)
    {
        Assert.Equal(online, format.HasOnlinePart());
        Assert.Equal(place, format.HasPlace());
    }
}
