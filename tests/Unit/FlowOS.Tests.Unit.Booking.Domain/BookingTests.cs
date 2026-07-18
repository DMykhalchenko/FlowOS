using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

public sealed class BookingTests
{
    [Fact]
    public void Create_WhenTenantSuspended_ThrowsTenantSuspended()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: true, bookerIsSlotInstructor: false));

        Assert.Equal("tenant.suspended", ex.Message);
    }

    // #3006 — the teacher of a class cannot take a seat in it. The scenario that proved this hole runs
    // against a real database and is therefore RequiresContainer, which the fast and ci gates skip — so
    // without this test the rule would be unguarded in every run that actually gates a merge.
    [Fact]
    public void Create_WhenBookerIsSlotInstructor_ThrowsInstructorCannotBookOwnClass()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: true));

        Assert.Equal("booking.instructor_cannot_book_own_class", ex.Message);
    }

    // A refusal that also turns away everyone else is a worse defect than the one being fixed, and it
    // would pass a suite that only ever asserts the refusal.
    [Fact]
    public void Create_WhenBookerIsNotSlotInstructor_CreatesTheBooking()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false);

        Assert.Single(booking.DomainEvents.OfType<BookingCreated>());
    }

    [Fact]
    public void Create_WithNoAttribution_LeavesAttributionNull()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false);

        Assert.Null(booking.Attribution);
    }

    [Fact]
    public void Create_WithAttribution_AttachesItToTheBooking()
    {
        var attribution = AttributionInfo.Capture("google", "cpc", "spring-sale", null, null, null);

        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, attribution: attribution);

        Assert.Equal(attribution, booking.Attribution);
    }

    // First-touch is captured once client-side (wwwroot/js/attribution.js) and, from that point on,
    // travels with the record unmodified — there is no method on Booking that can change it after
    // Create, so a later lifecycle transition (Confirm/Cancel) can never overwrite the first-touch
    // value with anything from a later visit.
    [Fact]
    public void Attribution_IsUnaffectedByLaterLifecycleTransitions()
    {
        var attribution = AttributionInfo.Capture("google", "cpc", "spring-sale", null, null, null);
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, attribution: attribution);

        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false);
        booking.Cancel(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(2), TimeSpan.FromMinutes(30), "client.cancel");

        Assert.Equal(attribution, booking.Attribution);
    }

    [Fact]
    public void Confirm_WhenNoCapacity_ThrowsClassIsFull()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.Confirm(remainingCapacity: 0, duplicateActiveBooking: false));

        Assert.Equal("booking.class_is_full", ex.Message);
    }

    [Fact]
    public void Confirm_WhenDuplicateActiveBooking_ThrowsDuplicateError()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.Confirm(remainingCapacity: 2, duplicateActiveBooking: true));

        Assert.Equal("booking.duplicate_active_booking", ex.Message);
    }

    [Fact]
    public void Cancel_WhenOutsideWindow_ThrowsCancellationWindowExpired()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false);

        var classStart = DateTimeOffset.UtcNow.AddHours(2);
        var now = classStart.AddMinutes(-10);
        var window = TimeSpan.FromMinutes(30);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.Cancel(now, classStart, window, "client.cancel"));

        Assert.Equal("booking.cancellation_window_expired", ex.Message);
    }

    [Fact]
    public void Lifecycle_EmitsCreatedConfirmedCancelledEvents()
    {
        var tenantId = TenantId.New();
        var booking = BookingAggregate.Create(tenantId, ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false);

        var classStart = DateTimeOffset.UtcNow.AddHours(4);
        var now = classStart.AddHours(-1);
        booking.Cancel(now, classStart, TimeSpan.FromMinutes(30), "client.cancel");

        Assert.NotNull(booking.DomainEvents.OfType<BookingCreated>().SingleOrDefault());
        Assert.NotNull(booking.DomainEvents.OfType<BookingConfirmed>().SingleOrDefault());
        var cancelled = booking.DomainEvents.OfType<BookingCancelled>().SingleOrDefault();
        Assert.NotNull(cancelled);
        Assert.Equal(tenantId, cancelled!.TenantId);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
    }

    // #2559 — the cancellation must say WHICH SEAT freed up and WHOSE it was.
    //
    // It did not, and that is why the waitlist behind that seat was never offered it: `BookingCancelled`
    // carried a booking id and a reason, and nothing else, so there was nothing an answer could have been
    // about. Its sibling `BookingCreated` has carried both from the start — one aggregate, two events,
    // quietly diverged.
    //
    // The test above could not see it. It asserted the event EXISTS and names its tenant, which was true
    // the whole time the feature was broken. An event's poverty is invisible until somebody tries to
    // answer it.
    [Fact]
    public void Cancel_NamesTheSeatThatFreedUp_SoTheQueueCanBeOffered()
    {
        var clientId = ClientId.New();
        var slotId = SlotId.New();
        var booking = BookingAggregate.Create(TenantId.New(), clientId, slotId, tenantSuspended: false, bookerIsSlotInstructor: false);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false);

        var classStart = DateTimeOffset.UtcNow.AddHours(4);
        booking.Cancel(classStart.AddHours(-1), classStart, TimeSpan.FromMinutes(30), "client.cancel");

        var cancelled = booking.DomainEvents.OfType<BookingCancelled>().Single();
        Assert.Equal(slotId, cancelled.SlotId);
        Assert.Equal(clientId, cancelled.ClientId);
    }
}
