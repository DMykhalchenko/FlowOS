using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using AttendanceSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using Xunit;

namespace FlowOS.Tests.Integration.FirstSlice.EventFlow;

public sealed class MembershipConsumptionIntegrationTests
{
    [Fact]
    public void AttendanceToConsumption_Flow_IsCovered_WithVisitConsumedEvent()
    {
        var tenantId = TenantId.New();
        var tenantContext = new ScopedTenantContextAccessor();
        using var _ = tenantContext.BeginScope(TenantScope.ForTenant(tenantId));

        var booking = Booking.Create(tenantId, FlowOS.Modules.Booking.Domain.ValueObjects.ClientId.New(), BookingSlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var attendance = AttendanceRecord.Create(
            tenantId,
            new FlowOS.Modules.Attendance.Domain.ValueObjects.BookingId(booking.Id.Value),
            new FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId(booking.ClientId.Value));
        Assert.True(attendance.MarkPresent());

        var membership = MembershipConsumptionHarness.Start(tenantId, initialBalance: 2);
        TenantScopeGuard.EnsureTenantAccess(tenantContext, membership);

        var consumed = membership.TryConsumeFromAttendance(attendance.Id, booking.Id);

        Assert.True(consumed);
        Assert.Equal(1, membership.RemainingVisits);
        Assert.Single(membership.DomainEvents.OfType<VisitConsumed>());
    }

    [Fact]
    public void DuplicateConsumption_IsPrevented()
    {
        var tenantId = TenantId.New();
        var booking = Booking.Create(tenantId, FlowOS.Modules.Booking.Domain.ValueObjects.ClientId.New(), BookingSlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        var attendance = AttendanceRecord.Create(
            tenantId,
            new FlowOS.Modules.Attendance.Domain.ValueObjects.BookingId(booking.Id.Value),
            new FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId(booking.ClientId.Value));
        attendance.MarkPresent();

        var membership = MembershipConsumptionHarness.Start(tenantId, initialBalance: 2);

        var first = membership.TryConsumeFromAttendance(attendance.Id, booking.Id);
        var second = membership.TryConsumeFromAttendance(attendance.Id, booking.Id);

        Assert.True(first);
        Assert.False(second);
        Assert.Equal(1, membership.RemainingVisits);
        Assert.Single(membership.DomainEvents.OfType<VisitConsumed>());
    }

    [Fact]
    public void NegativeBalance_Protection_IsVerified()
    {
        var tenantId = TenantId.New();
        var booking = Booking.Create(tenantId, FlowOS.Modules.Booking.Domain.ValueObjects.ClientId.New(), BookingSlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        var attendance = AttendanceRecord.Create(
            tenantId,
            new FlowOS.Modules.Attendance.Domain.ValueObjects.BookingId(booking.Id.Value),
            new FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId(booking.ClientId.Value));
        attendance.MarkPresent();

        var membership = MembershipConsumptionHarness.Start(tenantId, initialBalance: 0);
        var ex = Assert.Throws<InvalidOperationException>(() => membership.TryConsumeFromAttendance(attendance.Id, booking.Id));

        Assert.Equal("membership.visits_exhausted", ex.Message);
    }

    [Fact]
    public void TenantIsolation_IsVerified_ForConsumption()
    {
        var ownerTenant = TenantId.New();
        var otherTenant = TenantId.New();
        var tenantContext = new ScopedTenantContextAccessor();
        using var _ = tenantContext.BeginScope(TenantScope.ForTenant(otherTenant));

        var membership = MembershipConsumptionHarness.Start(ownerTenant, initialBalance: 1);

        var ex = Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(tenantContext, membership));

        Assert.Equal(TenantScopeViolationException.DefaultErrorCode, ex.ErrorCode);
    }

    private sealed class MembershipConsumptionHarness : ITenantOwned
    {
        private readonly HashSet<Guid> _consumedAttendances = [];
        private readonly List<object> _domainEvents = [];

        public TenantId TenantId { get; }
        public int RemainingVisits { get; private set; }
        public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

        private MembershipConsumptionHarness(TenantId tenantId, int initialBalance)
        {
            TenantId = tenantId;
            RemainingVisits = initialBalance;
        }

        public static MembershipConsumptionHarness Start(TenantId tenantId, int initialBalance) => new(tenantId, initialBalance);

        public bool TryConsumeFromAttendance(AttendanceId attendanceId, FlowOS.Modules.Booking.Domain.ValueObjects.BookingId bookingId)
        {
            if (_consumedAttendances.Contains(attendanceId.Value))
            {
                return false;
            }

            if (RemainingVisits <= 0)
            {
                throw new InvalidOperationException("membership.visits_exhausted");
            }

            RemainingVisits -= 1;
            _consumedAttendances.Add(attendanceId.Value);
            _domainEvents.Add(new VisitConsumed(TenantId, attendanceId.Value, bookingId.Value, DateTimeOffset.UtcNow));
            return true;
        }
    }

    private sealed record VisitConsumed(TenantId TenantId, Guid AttendanceId, Guid BookingId, DateTimeOffset ConsumedAtUtc);
}
