using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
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
    public Task<IReadOnlyList<ActOccurrence>> FindSealedWithinReflectionWindowAsync(TenantId tenantId, TrustSubjectRef self, DateTimeOffset now, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<ActOccurrence>>(_store
            .Where(o => o.TenantId == tenantId
                && o.Status == OccurrenceStatus.Sealed
                && o.SealedAt is not null
                && o.SealedAt.Value >= now - ActOccurrence.ReflectionWindow
                && o.Parts.Any(p => p.Fulfilment == PartFulfilment.Present && p.Subject == self))
            .ToList());
    // Cross-tenant by design (#1753): no TenantId filter — the tally belongs to the subject.
    public Task<int> CountConductedBySubjectAsync(TrustSubjectRef subject, CancellationToken ct)
        => Task.FromResult(_store.Count(o => o.Status == OccurrenceStatus.Sealed
            && o.Parts.Any(p => p.Subject == subject
                && p.Fulfilment == PartFulfilment.Present
                && (p.Role == ActRole.Teacher || p.Role == ActRole.Host))));
    public Task<int> CountAttendedBySubjectAsync(TrustSubjectRef subject, CancellationToken ct)
        => Task.FromResult(_store.Count(o => o.Status == OccurrenceStatus.Sealed
            && o.Parts.Any(p => p.Subject == subject
                && p.Fulfilment == PartFulfilment.Present
                && p.Role == ActRole.Student)));
    public Task AddAsync(ActOccurrence occurrence, CancellationToken ct) { _store.Add(occurrence); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class GetOccurrencesAwaitingReflectionQueryHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    private static ActOccurrence SealedAct(out TrustSubjectRef teacher, out TrustSubjectRef host, out TrustSubjectRef student, TenantId? tenant = null)
    {
        host = ASubject(); teacher = ASubject(); student = ASubject();
        var occ = ActOccurrence.Open(tenant ?? Tenant, SlotId.New(), host);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.Seal(AlwaysAssembled);
        return occ;
    }

    [Fact]
    public async Task Inbox_ForPresentStudent_ReturnsActWithTeacherAndHostEdges()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = SealedAct(out var teacher, out var host, out var student);
        await repo.AddAsync(occ, CancellationToken.None);

        var inbox = await new GetOccurrencesAwaitingReflectionQueryHandler(repo).HandleAsync(
            new GetOccurrencesAwaitingReflectionQuery(Tenant, student, occ.SealedAt!.Value), CancellationToken.None);

        var item = Assert.Single(inbox);
        Assert.Equal(occ.Id.Value, item.OccurrenceId);
        Assert.Equal(occ.SlotId.Value, item.SlotId);
        Assert.Equal(2, item.PendingEdges.Count);
        Assert.Contains(item.PendingEdges, e => e.Subject == teacher.Opaque && e.EdgeKind == ActRole.Teacher);
        Assert.Contains(item.PendingEdges, e => e.Subject == host.Opaque && e.EdgeKind == ActRole.Host);
    }

    [Fact]
    public async Task Inbox_OtherTenant_SeesNothing()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = SealedAct(out _, out _, out var student);
        await repo.AddAsync(occ, CancellationToken.None);

        var inbox = await new GetOccurrencesAwaitingReflectionQueryHandler(repo).HandleAsync(
            new GetOccurrencesAwaitingReflectionQuery(TenantId.New(), student, occ.SealedAt!.Value), CancellationToken.None);

        Assert.Empty(inbox);
    }

    [Fact]
    public async Task Inbox_IsSelfOnly_NonParticipantSeesNothing()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = SealedAct(out _, out _, out _);
        await repo.AddAsync(occ, CancellationToken.None);

        // Same tenant, but a subject who was never present in the act.
        var inbox = await new GetOccurrencesAwaitingReflectionQueryHandler(repo).HandleAsync(
            new GetOccurrencesAwaitingReflectionQuery(Tenant, ASubject(), occ.SealedAt!.Value), CancellationToken.None);

        Assert.Empty(inbox);
    }

    [Fact]
    public async Task Inbox_AfterWindow_ReturnsEmpty()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = SealedAct(out _, out _, out var student);
        await repo.AddAsync(occ, CancellationToken.None);

        var afterWindow = occ.SealedAt!.Value + ActOccurrence.ReflectionWindow + TimeSpan.FromMinutes(1);
        var inbox = await new GetOccurrencesAwaitingReflectionQueryHandler(repo).HandleAsync(
            new GetOccurrencesAwaitingReflectionQuery(Tenant, student, afterWindow), CancellationToken.None);

        Assert.Empty(inbox);
    }

    [Fact]
    public async Task Inbox_AfterSignallingEveryEdge_DropsTheAct()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = SealedAct(out var teacher, out var host, out var student);
        occ.IssueTrustSignal(student, teacher, ActRole.Teacher, TrustSentiment.Strengthened, occ.SealedAt!.Value);
        occ.IssueTrustSignal(student, host, ActRole.Host, TrustSentiment.Strengthened, occ.SealedAt!.Value);
        await repo.AddAsync(occ, CancellationToken.None);

        var inbox = await new GetOccurrencesAwaitingReflectionQueryHandler(repo).HandleAsync(
            new GetOccurrencesAwaitingReflectionQuery(Tenant, student, occ.SealedAt!.Value), CancellationToken.None);

        Assert.Empty(inbox);
    }

    private static readonly IPresenceProof AlwaysAssembled = new AlwaysAssembledStub();

    private sealed class AlwaysAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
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
