using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

public sealed class ScheduleSlotTests
{
    private static TimeRange ValidRange() =>
        new(DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2));

    [Fact]
    public void Create_WithInvalidTimeRange_ThrowsInvariantError()
    {
        var tenantId = TenantId.New();
        var invalidRange = new TimeRange(DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(tenantId, "Morning Yoga", invalidRange, 10));

        Assert.Equal("schedule.slot_invalid_time_range", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyTitle_ThrowsTitleRequired(string title)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), title, ValidRange(), 10));

        Assert.Equal("schedule.slot_title_required", ex.Message);
    }

    [Fact]
    public void Create_WithTitleTooLong_ThrowsTitleTooLong()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), new string('a', 121), ValidRange(), 10));

        Assert.Equal("schedule.slot_title_too_long", ex.Message);
    }

    [Fact]
    public void Create_WithValidInputs_EmitsScheduleCreated()
    {
        var tenantId = TenantId.New();

        var slot = ScheduleSlot.Create(tenantId, "Morning Vinyasa", ValidRange(), 12);

        var created = Assert.Single(slot.DomainEvents.OfType<ScheduleCreated>());
        Assert.Equal(tenantId, created.TenantId);
        Assert.Equal(12, created.Capacity);
        Assert.Equal("Morning Vinyasa", created.Title);
    }

    [Fact]
    public void Create_TrimsTitle()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "  Yin Yoga  ", ValidRange(), 8);

        Assert.Equal("Yin Yoga", slot.Title);
    }

    [Fact]
    public void Create_WithDiscipline_PersistsSlug()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, discipline: "Ashtanga Mysore");

        Assert.Equal("Ashtanga Mysore", slot.Discipline);
    }

    [Fact]
    public void Create_WithDiscipline_TrimsSlug()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, discipline: "  Yin  ");

        Assert.Equal("Yin", slot.Discipline);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutDiscipline_IsNull(string? discipline)
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, discipline: discipline);

        Assert.Null(slot.Discipline);
    }

    [Fact]
    public void Create_WithPrice_PersistsKopecks()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, priceKopecks: 25000);

        Assert.Equal(25000, slot.PriceKopecks);
    }

    [Fact]
    public void Create_WithZeroPrice_IsAllowed()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, priceKopecks: 0);

        Assert.Equal(0, slot.PriceKopecks);
    }

    [Fact]
    public void Create_WithoutPrice_IsNull()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8);

        Assert.Null(slot.PriceKopecks);
    }

    [Fact]
    public void Create_WithNegativePrice_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, priceKopecks: -1));

        Assert.Equal("schedule.price_negative", ex.Message);
    }

    [Fact]
    public void Create_WithDescription_PersistsAndTrims()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, description: "  A gentle morning practice.  ");

        Assert.Equal("A gentle morning practice.", slot.Description);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutDescription_IsNull(string? description)
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, description: description);

        Assert.Null(slot.Description);
    }

    [Fact]
    public void Create_WithDescriptionTooLong_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, description: new string('a', 2001)));

        Assert.Equal("schedule.slot_description_too_long", ex.Message);
    }

    // The 2000-char cap applies to the trimmed description — surrounding whitespace that pushes the raw
    // length over 2000 must not throw when the actual content fits.
    [Fact]
    public void Create_WithDescriptionExactly2000AfterTrim_Succeeds()
    {
        var content = new string('a', 2000);
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, description: "  " + content + "  ");

        Assert.Equal(content, slot.Description);
    }

    [Fact]
    public void Create_WithHall_CapacityWithinHall_Succeeds()
    {
        var hallId = HallId.New();

        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, hallId: hallId, hallCapacity: 10);

        Assert.Equal(hallId, slot.HallId);
        Assert.Equal(8, slot.Capacity);
    }

    [Fact]
    public void Create_WithHall_CapacityEqualsHall_Succeeds()
    {
        var hallId = HallId.New();

        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 10, hallId: hallId, hallCapacity: 10);

        Assert.Equal(hallId, slot.HallId);
    }

    [Fact]
    public void Create_WithHall_CapacityExceedsHall_ThrowsInvariantError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 11, hallId: HallId.New(), hallCapacity: 10));

        Assert.Equal("schedule.slot_capacity_exceeds_hall", ex.Message);
    }

    // ── UpdateDetails / UpdateTimeRange (#2173) ───────────────────────────

    [Fact]
    public void UpdateDetails_ChangesTitleDisciplineHallCapacityAndPrice()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8);
        var hallId = HallId.New();

        slot.UpdateDetails("New Title", "Yin", hallId, 12, 30000, hallCapacity: 20);

        Assert.Equal("New Title", slot.Title);
        Assert.Equal("Yin", slot.Discipline);
        Assert.Equal(hallId, slot.HallId);
        Assert.Equal(12, slot.Capacity);
        Assert.Equal(30000, slot.PriceKopecks);
    }

    [Fact]
    public void UpdateDetails_TrimsTitleAndDiscipline()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8);

        slot.UpdateDetails("  Flow  ", "  Yin  ", null, 8, null, null);

        Assert.Equal("Flow", slot.Title);
        Assert.Equal("Yin", slot.Discipline);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UpdateDetails_ClearsDisciplineToNull(string? discipline)
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, discipline: "Ashtanga");

        slot.UpdateDetails("Flow", discipline, null, 8, null, null);

        Assert.Null(slot.Discipline);
    }

    [Fact]
    public void UpdateDetails_EmptyTitle_ThrowsTitleRequired()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("   ", null, null, 8, null, null));

        Assert.Equal("schedule.slot_title_required", ex.Message);
    }

    [Fact]
    public void UpdateDetails_ZeroCapacity_ThrowsCapacityInvalid()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("Flow", null, null, 0, null, null));

        Assert.Equal("schedule.capacity_invalid", ex.Message);
    }

    [Fact]
    public void UpdateDetails_CapacityExceedsHall_ThrowsInvariantError()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("Flow", null, HallId.New(), 11, null, hallCapacity: 10));

        Assert.Equal("schedule.slot_capacity_exceeds_hall", ex.Message);
    }

    [Fact]
    public void UpdateDetails_ChangesDescription_AndTrims()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8);

        slot.UpdateDetails("Flow", null, null, 8, null, null, "  Updated blurb.  ");

        Assert.Equal("Updated blurb.", slot.Description);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UpdateDetails_ClearsDescriptionToNull(string? description)
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, description: "Original blurb");

        slot.UpdateDetails("Flow", null, null, 8, null, null, description);

        Assert.Null(slot.Description);
    }

    [Fact]
    public void UpdateDetails_DescriptionExactly2000AfterTrim_Succeeds()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8);
        var content = new string('a', 2000);

        slot.UpdateDetails("Flow", null, null, 8, null, null, "  " + content + "  ");

        Assert.Equal(content, slot.Description);
    }

    [Fact]
    public void UpdateDetails_DescriptionTooLong_Throws()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("Flow", null, null, 8, null, null, new string('a', 2001)));

        Assert.Equal("schedule.slot_description_too_long", ex.Message);
    }

    [Fact]
    public void UpdateDetails_NegativePrice_ThrowsPriceNegative()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("Flow", null, null, 8, -1, null));

        Assert.Equal("schedule.price_negative", ex.Message);
    }

    [Fact]
    public void UpdateDetails_WhenCancelled_ThrowsCancelledError()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8);
        slot.Cancel("ops.cancelled");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("Flow", null, null, 8, null, null));

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    [Fact]
    public void UpdateTimeRange_WhenCancelled_ThrowsCancelledError()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8);
        slot.Cancel("ops.cancelled");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateTimeRange(ValidRange()));

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    [Fact]
    public void OpenBooking_WhenCancelled_ThrowsCancelledError()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8);
        slot.Cancel("ops.cancelled");

        var ex = Assert.Throws<InvalidOperationException>(() => slot.OpenBooking());

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    [Fact]
    public void OpenBooking_FromDraft_EmitsBookingOpened()
    {
        var tenantId = TenantId.New();
        var slot = ScheduleSlot.Create(tenantId, "Flow", ValidRange(), 8);

        slot.OpenBooking();

        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
        var opened = Assert.Single(slot.DomainEvents.OfType<BookingOpened>());
        Assert.Equal(tenantId, opened.TenantId);
    }

    [Fact]
    public void ClaimByPractitioner_WhenDraft_ThrowsNotOpenForClaim()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.ClaimByPractitioner(StudioInstructorId.New()));

        Assert.Equal("schedule.slot_not_open_for_claim", ex.Message);
    }

    [Fact]
    public void ClaimByPractitioner_WhenCancelled_ThrowsCancelledError()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8);
        slot.Cancel("ops.cancelled");

        var ex = Assert.Throws<InvalidOperationException>(() => slot.ClaimByPractitioner(StudioInstructorId.New()));

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    [Fact]
    public void ClaimByPractitioner_WhenAlreadyAssigned_ThrowsAlreadyClaimed()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8);
        slot.OpenBooking();
        slot.AssignInstructor(StudioInstructorId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => slot.ClaimByPractitioner(StudioInstructorId.New()));

        Assert.Equal("schedule.slot_already_claimed", ex.Message);
    }

    [Fact]
    public void ClaimByPractitioner_WhenOpenAndUnassigned_AssignsAndEmitsSlotClaimedByPractitioner()
    {
        var tenantId = TenantId.New();
        var slot = ScheduleSlot.Create(tenantId, "Flow", ValidRange(), 8);
        slot.OpenBooking();
        var instructorId = StudioInstructorId.New();

        slot.ClaimByPractitioner(instructorId);

        Assert.Equal(instructorId, slot.InstructorId);
        var claimed = Assert.Single(slot.DomainEvents.OfType<SlotClaimedByPractitioner>());
        Assert.Equal(tenantId, claimed.TenantId);
        Assert.Equal(instructorId, claimed.InstructorId);
    }
}
