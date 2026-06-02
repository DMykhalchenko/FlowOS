using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Application;

file sealed class FakeAttendanceRepository : IAttendanceRepository
{
    private readonly List<AttendanceRecord> _store = [];
    public Task<AttendanceRecord?> FindByBookingAsync(TenantId tenantId, BookingId bookingId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(r => r.TenantId == tenantId && r.BookingId == bookingId));
    public Task AddAsync(AttendanceRecord record, CancellationToken ct) { _store.Add(record); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class AttendanceHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly BookingId Booking = BookingId.New();

    [Fact]
    public async Task MarkPresent_CreatesRecordAndReturnsPresent()
    {
        var repo = new FakeAttendanceRepository();
        var dto = await new MarkAttendanceHandler(repo).HandleAsync(
            new MarkAttendanceCommand(Tenant, Booking, AttendanceMark.Present), CancellationToken.None);

        Assert.Equal("Present", dto.Status);
    }

    [Fact]
    public async Task MarkPresent_IsIdempotentOnRepeat()
    {
        var repo = new FakeAttendanceRepository();
        var handler = new MarkAttendanceHandler(repo);
        await handler.HandleAsync(new MarkAttendanceCommand(Tenant, Booking, AttendanceMark.Present), CancellationToken.None);
        var dto = await handler.HandleAsync(new MarkAttendanceCommand(Tenant, Booking, AttendanceMark.Present), CancellationToken.None);

        Assert.Equal("Present", dto.Status);
    }

    [Fact]
    public async Task MarkNoShow_AfterPresent_Throws()
    {
        var repo = new FakeAttendanceRepository();
        var handler = new MarkAttendanceHandler(repo);
        await handler.HandleAsync(new MarkAttendanceCommand(Tenant, Booking, AttendanceMark.Present), CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new MarkAttendanceCommand(Tenant, Booking, AttendanceMark.NoShow), CancellationToken.None));
    }

    [Fact]
    public async Task GetAttendanceByBooking_ReturnsDto()
    {
        var repo = new FakeAttendanceRepository();
        await new MarkAttendanceHandler(repo).HandleAsync(
            new MarkAttendanceCommand(Tenant, Booking, AttendanceMark.Present), CancellationToken.None);

        var dto = await new GetAttendanceByBookingQueryHandler(repo).HandleAsync(
            new GetAttendanceByBookingQuery(Tenant, Booking), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal(Booking.Value, dto!.BookingId);
    }

    [Fact]
    public async Task GetAttendanceByBooking_WrongTenant_ReturnsNull()
    {
        var repo = new FakeAttendanceRepository();
        await new MarkAttendanceHandler(repo).HandleAsync(
            new MarkAttendanceCommand(Tenant, Booking, AttendanceMark.Present), CancellationToken.None);

        var dto = await new GetAttendanceByBookingQueryHandler(repo).HandleAsync(
            new GetAttendanceByBookingQuery(TenantId.New(), Booking), CancellationToken.None);

        Assert.Null(dto);
    }
}
