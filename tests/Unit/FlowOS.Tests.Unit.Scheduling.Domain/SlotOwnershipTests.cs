// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// DEC-094 rule 1 (#4543) — the owner of the event takes the payment, and the owner is not the venue.
// Before this field, WHERE a class happens, WHO teaches it and WHO owns it were all collapsed into
// TenantId, which made the venue the structural earner. These tests fix the separation: the tenant and
// the owner may agree (a studio's own class) and they may differ (a practitioner renting a hall), and
// nothing may produce a slot with no owner at all.
public sealed class SlotOwnershipTests
{
    private static readonly HallId Space = HallId.New();
    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    private static TimeRange ValidRange() =>
        new(DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2));

    [Fact]
    public void ASlotCreatedByAStudio_IsOwnedByThatStudio()
    {
        var tenantId = TenantId.New();

        var slot = ScheduleSlot.Create(tenantId, "Morning Yoga", ValidRange(), 10, "Hatha", Space);

        Assert.Equal(SlotOwnerKind.Studio, slot.Owner.Kind);
        Assert.Equal(tenantId.Value, slot.Owner.Id);
    }

    // Rule 2: an event may be created by a teacher holding a temporary host role. The hall still belongs
    // to the venue, so TenantId is unchanged — that is the whole point of the field. Asserting BOTH is
    // what makes this test evidence: an implementation that simply renamed TenantId would pass on the
    // owner alone.
    [Fact]
    public void ASlotCreatedByAPractitionerUnderAGrant_IsOwnedByThePractitioner_WhileTheVenueKeepsTheTenant()
    {
        var venue = TenantId.New();
        var practitioner = PlatformActorId.New();

        var slot = ScheduleSlot.Create(
            venue, "Morning Yoga", ValidRange(), 10, "Hatha", Space,
            ownedBy: SlotOwner.Practitioner(practitioner));

        Assert.Equal(SlotOwnerKind.Practitioner, slot.Owner.Kind);
        Assert.Equal(practitioner.Value, slot.Owner.Id);
        Assert.Equal(venue, slot.TenantId);
    }

    // "No code path produces an unowned slot" has to hold against a caller who passes an owner and gets
    // it wrong, not only against one who passes nothing. default(SlotOwner) is what an uninitialised
    // field, a failed lookup or a deserialised empty row reads as, and silently rewriting it to the
    // tenant would hand the venue an event a practitioner meant to own.
    [Fact]
    public void ASlotHandedADefaultOwner_IsRefused_RatherThanQuietlyGivenToTheTenant()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(
                TenantId.New(), "Morning Yoga", ValidRange(), 10, "Hatha", Space,
                ownedBy: default(SlotOwner)));

        Assert.Equal("schedule.slot_owner_required", ex.Message);
    }

    // A STUDIO owner names a venue, and the only venue that can own a class is the one hosting it. The
    // two fields are independent by design — that is DEC-094 — but not in this direction: a slot in
    // studio A owned by studio B routes its money to a party with no relationship to the class, and
    // ownership has no mutator, so the row would stay wrong permanently. The next caller by design is
    // rule 2's host-grant path, which resolves an owner from request input; this is the guard between a
    // wrong id there and the database. (Found in review, not by the original test set.)
    [Fact]
    public void ASlotOwnedByADifferentStudioThanItsVenue_IsRefused()
    {
        var venue = TenantId.New();
        var otherStudio = TenantId.New();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(
                venue, "Morning Yoga", ValidRange(), 10, "Hatha", Space,
                ownedBy: SlotOwner.Studio(otherStudio)));

        Assert.Equal("schedule.slot_owner_tenant_mismatch", ex.Message);
    }

    [Fact]
    public void ASeriesOwnedByADifferentStudioThanItsVenue_IsRefused()
    {
        var venue = TenantId.New();
        var otherStudio = TenantId.New();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            RecurringSchedule.Create(
                venue, "Monday Yoga", "Hatha", 10, null, DayOfWeek.Monday,
                TimeSpan.FromHours(9), TimeSpan.FromHours(1), Space,
                ownedBy: SlotOwner.Studio(otherStudio)));

        Assert.Equal("scheduling.recurring_owner_tenant_mismatch", ex.Message);
    }

    // The mirror of the rule above, and the reason it is scoped to Studio: a PRACTITIONER owner is
    // supposed to be a party outside the venue. If the guard were written as "the owner must match the
    // tenant" it would pass this file's other tests and forbid hoteling itself.
    [Fact]
    public void APractitionerOwnerIsNotConstrainedByTheVenue_BecauseThatIsWhatHotelingIs()
    {
        var venue = TenantId.New();
        var practitioner = PlatformActorId.New();

        var slot = ScheduleSlot.Create(
            venue, "Morning Yoga", ValidRange(), 10, "Hatha", Space,
            ownedBy: SlotOwner.Practitioner(practitioner));

        Assert.Equal(SlotOwner.Practitioner(practitioner), slot.Owner);
    }

    [Fact]
    public void ASeriesHandedADefaultOwner_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            RecurringSchedule.Create(
                TenantId.New(), "Monday Yoga", "Hatha", 10, null, DayOfWeek.Monday,
                TimeSpan.FromHours(9), TimeSpan.FromHours(1), Space, ownedBy: default(SlotOwner)));

        Assert.Equal("scheduling.recurring_owner_required", ex.Message);
    }

    // The sibling-divergence hazard this module has paid for twice — RecurringSchedule was missing the
    // Discipline ScheduleSlot carried (#2507) and then the Hall (#2530), both found by a build error
    // after the design was already settled. Ownership is the third field of that shape, and it is the one
    // where divergence would be SILENT rather than a compile break: MaterialiseSlots could omit the
    // argument and every occurrence would fall back to the tenant, handing a practitioner's weekly class
    // back to the venue with nothing failing.
    [Fact]
    public void EveryOccurrenceOfAPractitionersSeries_InheritsThePractitionersOwnership_NotTheVenues()
    {
        var venue = TenantId.New();
        var practitioner = PlatformActorId.New();

        var series = RecurringSchedule.Create(
            venue, "Monday Yoga", "Hatha", 10, null, DayOfWeek.Monday,
            TimeSpan.FromHours(9), TimeSpan.FromHours(1), Space,
            ownedBy: SlotOwner.Practitioner(practitioner));

        var slots = series.MaterialiseSlots(
            new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 9, 30, 0, 0, 0, TimeSpan.Zero),
            Kyiv);

        Assert.NotEmpty(slots);
        Assert.All(slots, s =>
        {
            Assert.Equal(SlotOwnerKind.Practitioner, s.Owner.Kind);
            Assert.Equal(practitioner.Value, s.Owner.Id);
            Assert.Equal(venue, s.TenantId);
        });
    }

    [Fact]
    public void AStudiosSeries_MaterialisesStudioOwnedOccurrences()
    {
        var tenantId = TenantId.New();

        var series = RecurringSchedule.Create(
            tenantId, "Monday Yoga", "Hatha", 10, null, DayOfWeek.Monday,
            TimeSpan.FromHours(9), TimeSpan.FromHours(1), Space);

        var slots = series.MaterialiseSlots(
            new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 9, 30, 0, 0, 0, TimeSpan.Zero),
            Kyiv);

        Assert.NotEmpty(slots);
        Assert.All(slots, s => Assert.Equal(SlotOwner.Studio(tenantId), s.Owner));
    }

    // A consumer must never have to re-derive the earner from TenantId — that inference is exactly the
    // defect DEC-094 names. So the events carry it.
    [Fact]
    public void ScheduleCreated_CarriesTheOwner()
    {
        var venue = TenantId.New();
        var practitioner = PlatformActorId.New();

        var slot = ScheduleSlot.Create(
            venue, "Morning Yoga", ValidRange(), 10, "Hatha", Space,
            ownedBy: SlotOwner.Practitioner(practitioner));

        var created = Assert.Single(slot.DomainEvents.OfType<ScheduleCreated>());
        Assert.Equal(SlotOwner.Practitioner(practitioner), created.Owner);
    }

    [Fact]
    public void ScheduleUpdated_CarriesTheOwner_AndAnEditDoesNotMoveIt()
    {
        var venue = TenantId.New();
        var practitioner = PlatformActorId.New();

        var slot = ScheduleSlot.Create(
            venue, "Morning Yoga", ValidRange(), 10, "Hatha", Space,
            ownedBy: SlotOwner.Practitioner(practitioner));
        slot.ClearDomainEvents();

        slot.UpdateDetails("Evening Yoga", "Hatha", Space, capacity: 10, priceKopecks: null, hallCapacity: null);

        var updated = Assert.Single(slot.DomainEvents.OfType<ScheduleUpdated>());
        Assert.Equal(SlotOwner.Practitioner(practitioner), updated.Owner);
        Assert.Equal(SlotOwner.Practitioner(practitioner), slot.Owner);
    }

    [Fact]
    public void RecurringSlotsMaterialised_CarriesTheOwner()
    {
        var venue = TenantId.New();
        var practitioner = PlatformActorId.New();

        var series = RecurringSchedule.Create(
            venue, "Monday Yoga", "Hatha", 10, null, DayOfWeek.Monday,
            TimeSpan.FromHours(9), TimeSpan.FromHours(1), Space,
            ownedBy: SlotOwner.Practitioner(practitioner));

        series.MaterialiseSlots(
            new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 9, 30, 0, 0, 0, TimeSpan.Zero),
            Kyiv);

        var materialised = Assert.Single(series.DomainEvents.OfType<RecurringSlotsMaterialised>());
        Assert.Equal(SlotOwner.Practitioner(practitioner), materialised.Owner);
    }

    // A hall move is a change of VENUE, and rule 1 separates the two precisely so that moving the room
    // does not move the money. UpdateDetails takes a hallId, so this is the one existing mutator that
    // could plausibly drag ownership with it.
    [Fact]
    public void MovingASlotToAnotherHall_LeavesItsOwnerWhereItWas()
    {
        var venue = TenantId.New();
        var practitioner = PlatformActorId.New();

        var slot = ScheduleSlot.Create(
            venue, "Morning Yoga", ValidRange(), 10, "Hatha", Space,
            ownedBy: SlotOwner.Practitioner(practitioner));

        slot.UpdateDetails("Morning Yoga", "Hatha", HallId.New(), capacity: 10, priceKopecks: null, hallCapacity: null);

        Assert.Equal(SlotOwner.Practitioner(practitioner), slot.Owner);
    }
}
