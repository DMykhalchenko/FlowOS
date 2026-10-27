using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using AttendanceBookingId = FlowOS.Modules.Attendance.Domain.ValueObjects.BookingId;
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;
using BookingBookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using AttendanceSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Integration.FirstSlice.EventFlow;

/// <summary>
/// Explicit tenant isolation suite for the first vertical slice.
/// Covers INV-X-001 (cross-tenant isolation) and INV-X-003 (event tenant context)
/// for Client, Booking, Attendance, Memberships, and Notifications.
/// </summary>
public sealed class TenantIsolationFirstSliceTests
{
    // ── Client ──────────────────────────────────────────────────────────────

    [Fact]
    public void Client_TenantId_PropagatesIntoCreatedEvent()
    {
        var tenant = TenantId.New();
        var client = Client.Create(tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        var evt = Assert.Single(client.DomainEvents.OfType<ClientCreated>());
        Assert.Equal(tenant, evt.TenantId);
        Assert.Equal(tenant, client.TenantId);
    }

    [Fact]
    public void Client_CrossTenantAccess_IsDenied()
    {
        var ownerTenant = TenantId.New();
        var otherTenant = TenantId.New();
        var ctx = new ScopedTenantContextAccessor();
        using var _ = ctx.BeginScope(TenantScope.ForTenant(otherTenant));

        var client = Client.Create(ownerTenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(ctx, client));
    }

    [Fact]
    public void Client_SameTenantAccess_IsPermitted()
    {
        var tenant = TenantId.New();
        var ctx = new ScopedTenantContextAccessor();
        using var _ = ctx.BeginScope(TenantScope.ForTenant(tenant));

        var client = Client.Create(tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);

        // Must not throw.
        TenantScopeGuard.EnsureTenantAccess(ctx, client);
    }

    // ── Booking ─────────────────────────────────────────────────────────────

    [Fact]
    public void Booking_TenantId_PropagatesIntoCreatedAndConfirmedEvents()
    {
        var tenant = TenantId.New();
        var booking = Booking.Create(tenant, FlowOS.Modules.Booking.Domain.ValueObjects.ClientId.New(), BookingSlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        Assert.Equal(tenant, booking.DomainEvents.OfType<BookingCreated>().Single().TenantId);
        Assert.Equal(tenant, booking.DomainEvents.OfType<BookingConfirmed>().Single().TenantId);
    }

    [Fact]
    public void Booking_CrossTenantAccess_IsDenied()
    {
        var ownerTenant = TenantId.New();
        var otherTenant = TenantId.New();
        var ctx = new ScopedTenantContextAccessor();
        using var _ = ctx.BeginScope(TenantScope.ForTenant(otherTenant));

        var booking = Booking.Create(ownerTenant, FlowOS.Modules.Booking.Domain.ValueObjects.ClientId.New(), BookingSlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(ctx, booking));
    }

    [Fact]
    public void Booking_EventsFromDifferentTenants_AreDistinguishableByTenantId()
    {
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var bookingA = Booking.Create(tenantA, FlowOS.Modules.Booking.Domain.ValueObjects.ClientId.New(), BookingSlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        var bookingB = Booking.Create(tenantB, FlowOS.Modules.Booking.Domain.ValueObjects.ClientId.New(), BookingSlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        Assert.NotEqual(
            bookingA.DomainEvents.OfType<BookingCreated>().Single().TenantId,
            bookingB.DomainEvents.OfType<BookingCreated>().Single().TenantId);
    }

    // ── Attendance ──────────────────────────────────────────────────────────

    [Fact]
    public void Attendance_TenantId_PropagatesIntoMarkedEvent()
    {
        var tenant = TenantId.New();
        var record = AttendanceRecord.Create(tenant, AttendanceBookingId.New(), new AttendanceClientId(Guid.NewGuid()));
        record.MarkPresent();

        var evt = Assert.Single(record.DomainEvents.OfType<AttendanceMarked>());
        Assert.Equal(tenant, evt.TenantId);
    }

    [Fact]
    public void Attendance_CrossTenantAccess_IsDenied()
    {
        var ownerTenant = TenantId.New();
        var otherTenant = TenantId.New();
        var ctx = new ScopedTenantContextAccessor();
        using var _ = ctx.BeginScope(TenantScope.ForTenant(otherTenant));

        var record = AttendanceRecord.Create(ownerTenant, AttendanceBookingId.New(), new AttendanceClientId(Guid.NewGuid()));

        Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(ctx, record));
    }

    // ── Membership usage ────────────────────────────────────────────────────

    [Fact]
    public void MembershipUsage_TenantId_PropagatesIntoVisitConsumedEvent()
    {
        var tenant = TenantId.New();
        var harness = MembershipHarness.Start(tenant, initialVisits: 2);
        harness.Consume(AttendanceId.New());

        var evt = Assert.Single(harness.DomainEvents.OfType<VisitConsumedEvent>());
        Assert.Equal(tenant, evt.TenantId);
    }

    [Fact]
    public void MembershipUsage_CrossTenantAccess_IsDenied()
    {
        var ownerTenant = TenantId.New();
        var otherTenant = TenantId.New();
        var ctx = new ScopedTenantContextAccessor();
        using var _ = ctx.BeginScope(TenantScope.ForTenant(otherTenant));

        var harness = MembershipHarness.Start(ownerTenant, initialVisits: 1);

        Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(ctx, harness));
    }

    // ── Notifications ────────────────────────────────────────────────────────

    [Fact]
    public void Notification_TenantId_PropagatesIntoRequestedAndSentEvents()
    {
        var tenant = TenantId.New();
        var notification = NotificationRequest.Create(
            tenant,
            NotificationChannel.Email,
            "attendance.present",
            "client:isolation-test",
            "attendance:ref",
            channelConfigured: true,
            duplicateRequest: false);
        notification.MarkSent("attempt-1", "msg-id", DateTimeOffset.UtcNow);

        Assert.Equal(tenant, notification.DomainEvents.OfType<NotificationRequested>().Single().TenantId);
        Assert.Equal(tenant, notification.DomainEvents.OfType<NotificationSent>().Single().TenantId);
    }

    [Fact]
    public void Notification_CrossTenantAccess_IsDenied()
    {
        var ownerTenant = TenantId.New();
        var otherTenant = TenantId.New();
        var ctx = new ScopedTenantContextAccessor();
        using var _ = ctx.BeginScope(TenantScope.ForTenant(otherTenant));

        var notification = NotificationRequest.Create(
            ownerTenant,
            NotificationChannel.Telegram,
            "booking.confirmed",
            "client:isolation-test",
            "booking:ref",
            channelConfigured: true,
            duplicateRequest: false);

        Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(ctx, notification));
    }

    // ── Full chain isolation ──────────────────────────────────────────────────

    [Fact]
    public void FullChain_AllSegments_CarryMatchingTenantId()
    {
        var tenant = TenantId.New();
        var ctx = new ScopedTenantContextAccessor();
        using var _ = ctx.BeginScope(TenantScope.ForTenant(tenant));

        var client = Client.Create(tenant, "Ana", "Doe", "ana@example.com", gdprConsentGiven: true);
        var booking = Booking.Create(tenant, FlowOS.Modules.Booking.Domain.ValueObjects.ClientId.New(), BookingSlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        var attendance = AttendanceRecord.Create(tenant, new AttendanceBookingId(booking.Id.Value), new AttendanceClientId(booking.ClientId.Value));
        attendance.MarkPresent();
        var membership = MembershipHarness.Start(tenant, initialVisits: 3);
        membership.Consume(attendance.Id);
        var notification = NotificationRequest.Create(
            tenant, NotificationChannel.Email, "visit.consumed",
            "client:chain-test", $"attendance:{attendance.Id}",
            channelConfigured: true, duplicateRequest: false);

        TenantScopeGuard.EnsureTenantAccess(ctx, client);
        TenantScopeGuard.EnsureTenantAccess(ctx, booking);
        TenantScopeGuard.EnsureTenantAccess(ctx, attendance);
        TenantScopeGuard.EnsureTenantAccess(ctx, membership);
        TenantScopeGuard.EnsureTenantAccess(ctx, notification);

        Assert.Equal(tenant, client.DomainEvents.OfType<ClientCreated>().Single().TenantId);
        Assert.Equal(tenant, booking.DomainEvents.OfType<BookingCreated>().Single().TenantId);
        Assert.Equal(tenant, attendance.DomainEvents.OfType<AttendanceMarked>().Single().TenantId);
        Assert.Equal(tenant, membership.DomainEvents.OfType<VisitConsumedEvent>().Single().TenantId);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private sealed class MembershipHarness : ITenantOwned
    {
        private readonly HashSet<Guid> _consumed = [];
        private readonly List<object> _events = [];

        public TenantId TenantId { get; }
        public int RemainingVisits { get; private set; }
        public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

        private MembershipHarness(TenantId tenantId, int initialVisits)
        {
            TenantId = tenantId;
            RemainingVisits = initialVisits;
        }

        public static MembershipHarness Start(TenantId tenantId, int initialVisits) => new(tenantId, initialVisits);

        public void Consume(AttendanceId attendanceId)
        {
            if (_consumed.Contains(attendanceId.Value)) return;
            if (RemainingVisits <= 0) throw new InvalidOperationException("membership.visits_exhausted");
            RemainingVisits--;
            _consumed.Add(attendanceId.Value);
            _events.Add(new VisitConsumedEvent(TenantId, attendanceId.Value, DateTimeOffset.UtcNow));
        }
    }

    private sealed record VisitConsumedEvent(TenantId TenantId, Guid AttendanceId, DateTimeOffset ConsumedAtUtc);
}
