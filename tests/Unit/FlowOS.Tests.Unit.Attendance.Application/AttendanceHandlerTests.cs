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

internal sealed class FakeActOccurrenceRepository : IActOccurrenceRepository
{
    private readonly List<ActOccurrence> _store = [];
    public Task<ActOccurrence?> FindAsync(ActOccurrenceId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(o => o.Id == id && o.TenantId == tenantId));
    public Task<ActOccurrence?> FindBySlotAsync(SlotId slotId, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(o => o.SlotId == slotId && o.TenantId == tenantId));
    public Task AddAsync(ActOccurrence occurrence, CancellationToken ct) { _store.Add(occurrence); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class RecordPartNotFulfilledHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset PastStart = DateTimeOffset.UtcNow.AddHours(-1);
    private static readonly DateTimeOffset FutureStart = DateTimeOffset.UtcNow.AddMinutes(5);

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    [Fact]
    public async Task RecordPartNotFulfilled_AfterWindow_Succeeds()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), ASubject());
        await repo.AddAsync(occ, CancellationToken.None);

        var command = new RecordPartNotFulfilledCommand(Tenant, occ.Id, ActRole.Teacher, PastStart);
        await new RecordPartNotFulfilledHandler(repo).HandleAsync(command, CancellationToken.None);

        Assert.Single(occ.Parts, p => p.Role == ActRole.Teacher && p.Fulfilment == PartFulfilment.NotFulfilled);
    }

    [Fact]
    public async Task RecordPartNotFulfilled_BeforeWindow_Throws()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), ASubject());
        await repo.AddAsync(occ, CancellationToken.None);

        var command = new RecordPartNotFulfilledCommand(Tenant, occ.Id, ActRole.Teacher, FutureStart);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RecordPartNotFulfilledHandler(repo).HandleAsync(command, CancellationToken.None));

        Assert.Equal("attendance.window_not_expired", ex.Message);
    }
}
