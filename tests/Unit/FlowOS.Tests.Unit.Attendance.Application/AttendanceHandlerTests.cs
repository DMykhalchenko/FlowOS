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
    // #2595 — the act knows its studio, so a person who has no tenant can still reflect on it.
    public Task<TenantId?> FindTenantOfAsync(ActOccurrenceId id, CancellationToken ct)
        => Task.FromResult<TenantId?>(_store.FirstOrDefault(o => o.Id == id)?.TenantId);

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
    // #2601 — the same window, across every studio: the person's question has no tenant.
    // #3161 — any part for the subject, mirroring the real repository: a timed-out participant's part is
    // NotFulfilled, and the handler decides self-attestability. Filtering to Present here would make the
    // fake unable to reproduce the very case the widening added.
    public Task<IReadOnlyList<ActOccurrence>> FindSealedWithinReflectionWindowForSubjectAsync(TrustSubjectRef self, DateTimeOffset now, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<ActOccurrence>>(_store
            .Where(o => o.Status == OccurrenceStatus.Sealed
                && o.SealedAt is not null
                && o.SealedAt.Value >= now - ActOccurrence.ReflectionWindow
                && o.Parts.Any(p => p.Subject == self))
            .ToList());

    // Cross-tenant by design (#1753): no TenantId filter — the tally belongs to the subject.
    public Task<int> CountConductedBySubjectAsync(TrustSubjectRef subject, CancellationToken ct)
        => Task.FromResult(_store.Count(o => o.Status == OccurrenceStatus.Sealed
            && o.Parts.Any(p => p.Subject == subject
                && p.Fulfilment == PartFulfilment.Present
                && (p.Role == ActRole.Teacher || p.Role == ActRole.Host))));
    // Built ON the singular method rather than reimplementing its filter, so the fake cannot drift from
    // itself the way the real batch and singular pair could (#2818).
    public async Task<IReadOnlyDictionary<TrustSubjectRef, int>> CountConductedBySubjectsAsync(
        IReadOnlyCollection<TrustSubjectRef> subjects, CancellationToken ct)
    {
        var counts = new Dictionary<TrustSubjectRef, int>();
        foreach (var subject in subjects.Distinct())
        {
            var n = await CountConductedBySubjectAsync(subject, ct);
            if (n > 0)
                counts[subject] = n;
        }
        return counts;
    }

    public Task<int> CountAttendedBySubjectAsync(TrustSubjectRef subject, CancellationToken ct)
        => Task.FromResult(_store.Count(o => o.Status == OccurrenceStatus.Sealed
            && o.Parts.Any(p => p.Subject == subject
                && p.Fulfilment == PartFulfilment.Present
                && p.Role == ActRole.Student)));
    // #2093
    public Task<IReadOnlyDictionary<string, int>> GetConductedDisciplineDistributionAsync(TrustSubjectRef subject, CancellationToken ct)
        => Task.FromResult<IReadOnlyDictionary<string, int>>(_store
            .Where(o => o.Status == OccurrenceStatus.Sealed
                && o.Discipline is not null
                && o.Parts.Any(p => p.Subject == subject
                    && p.Fulfilment == PartFulfilment.Present
                    && (p.Role == ActRole.Teacher || p.Role == ActRole.Host)))
            .GroupBy(o => o.Discipline!)
            .ToDictionary(g => g.Key, g => g.Count()));
    public Task<IReadOnlyDictionary<string, int>> GetAttendedDisciplineDistributionAsync(TrustSubjectRef subject, CancellationToken ct)
        => Task.FromResult<IReadOnlyDictionary<string, int>>(_store
            .Where(o => o.Status == OccurrenceStatus.Sealed
                && o.Discipline is not null
                && o.Parts.Any(p => p.Subject == subject
                    && p.Fulfilment == PartFulfilment.Present
                    && p.Role == ActRole.Student))
            .GroupBy(o => o.Discipline!)
            .ToDictionary(g => g.Key, g => g.Count()));
    public Task<IReadOnlyList<SealedOccurrenceRef>> ListAttendedBySubjectAsync(TrustSubjectRef subject, int limit, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<SealedOccurrenceRef>>(_store
            .Where(o => o.Status == OccurrenceStatus.Sealed
                && o.Parts.Any(p => p.Subject == subject && p.Fulfilment == PartFulfilment.Present && p.Role == ActRole.Student))
            .OrderByDescending(o => o.SealedAt)
            .Take(limit)
            .Select(o => new SealedOccurrenceRef(o.SlotId.Value, o.TenantId.Value, o.SealedAt!.Value))
            .ToList());
    public Task<IReadOnlyList<SealedOccurrenceRef>> ListConductedBySubjectAsync(TrustSubjectRef subject, int limit, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<SealedOccurrenceRef>>(_store
            .Where(o => o.Status == OccurrenceStatus.Sealed
                && o.Parts.Any(p => p.Subject == subject && p.Fulfilment == PartFulfilment.Present && (p.Role == ActRole.Teacher || p.Role == ActRole.Host)))
            .OrderByDescending(o => o.SealedAt)
            .Take(limit)
            .Select(o => new SealedOccurrenceRef(o.SlotId.Value, o.TenantId.Value, o.SealedAt!.Value))
            .ToList());
    // DEC-059 / #3143 — grace anchored on ExpectedEndAt (not OpenedAt), Open OR Closing. Mirrors the real
    // repository query exactly.
    public Task<IReadOnlyList<OpenOccurrenceRef>> FindOpenPastGraceAsync(DateTimeOffset cutoff, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<OpenOccurrenceRef>>(_store
            .Where(o => (o.Status == OccurrenceStatus.Open || o.Status == OccurrenceStatus.Closing)
                && o.ExpectedEndAt <= cutoff)
            .Select(o => new OpenOccurrenceRef(o.Id.Value, o.TenantId.Value))
            .ToList());
    public Task AddAsync(ActOccurrence occurrence, CancellationToken ct) { _store.Add(occurrence); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class GetOccurrencesBySubjectQueryHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    private sealed class AlwaysAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
    private static readonly IPresenceProof Assembled = new AlwaysAssembledStub();

    private static ActOccurrence Sealed(TrustSubjectRef host, TrustSubjectRef teacher, TrustSubjectRef student, TenantId? tenant = null)
    {
        var occ = ActOccurrence.Open(tenant ?? Tenant, SlotId.New(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.Seal(Assembled);
        return occ;
    }

    [Fact]
    public async Task AttendedList_ReturnsStudentSealedEvent_WithSlotAndTenant()
    {
        var repo = new FakeActOccurrenceRepository();
        TrustSubjectRef host = ASubject(), teacher = ASubject(), student = ASubject();
        var occ = Sealed(host, teacher, student);
        await repo.AddAsync(occ, CancellationToken.None);

        var list = await new GetAttendedOccurrencesBySubjectQueryHandler(repo)
            .HandleAsync(new GetAttendedOccurrencesBySubjectQuery(student), CancellationToken.None);

        var row = Assert.Single(list);
        Assert.Equal(occ.SlotId.Value, row.SlotId);
        Assert.Equal(Tenant.Value, row.TenantId);
        Assert.Equal(occ.SealedAt!.Value, row.SealedAt);
    }

    [Fact]
    public async Task ConductedList_ReturnsTeacherAndHost_ButNotStudent()
    {
        var repo = new FakeActOccurrenceRepository();
        TrustSubjectRef host = ASubject(), teacher = ASubject(), student = ASubject();
        await repo.AddAsync(Sealed(host, teacher, student), CancellationToken.None);

        var handler = new GetConductedOccurrencesBySubjectQueryHandler(repo);
        Assert.Single(await handler.HandleAsync(new GetConductedOccurrencesBySubjectQuery(teacher), CancellationToken.None));
        Assert.Single(await handler.HandleAsync(new GetConductedOccurrencesBySubjectQuery(host), CancellationToken.None));
        // A student never conducted — the conducted list (Teacher/Host) excludes them.
        Assert.Empty(await handler.HandleAsync(new GetConductedOccurrencesBySubjectQuery(student), CancellationToken.None));
    }

    [Fact]
    public async Task AttendedList_IsPartitionedBySubject_NotTenant()
    {
        var repo = new FakeActOccurrenceRepository();
        var student = ASubject();
        await repo.AddAsync(Sealed(ASubject(), ASubject(), student, TenantId.New()), CancellationToken.None);
        await repo.AddAsync(Sealed(ASubject(), ASubject(), student, TenantId.New()), CancellationToken.None);

        var list = await new GetAttendedOccurrencesBySubjectQueryHandler(repo)
            .HandleAsync(new GetAttendedOccurrencesBySubjectQuery(student), CancellationToken.None);

        Assert.Equal(2, list.Count); // cross-tenant by design (#1753)
    }

    [Fact]
    public async Task List_NonParticipant_SeesNothing()
    {
        var repo = new FakeActOccurrenceRepository();
        await repo.AddAsync(Sealed(ASubject(), ASubject(), ASubject()), CancellationToken.None);

        var list = await new GetAttendedOccurrencesBySubjectQueryHandler(repo)
            .HandleAsync(new GetAttendedOccurrencesBySubjectQuery(ASubject()), CancellationToken.None);

        Assert.Empty(list);
    }

    [Fact]
    public async Task AttendedList_RespectsLimit()
    {
        var repo = new FakeActOccurrenceRepository();
        var student = ASubject();
        for (var i = 0; i < 5; i++)
            await repo.AddAsync(Sealed(ASubject(), ASubject(), student), CancellationToken.None);

        var list = await new GetAttendedOccurrencesBySubjectQueryHandler(repo)
            .HandleAsync(new GetAttendedOccurrencesBySubjectQuery(student, Limit: 3), CancellationToken.None);

        Assert.Equal(3, list.Count);
    }
}

public sealed class GetOccurrencesAwaitingReflectionQueryHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    private static ActOccurrence SealedAct(out TrustSubjectRef teacher, out TrustSubjectRef host, out TrustSubjectRef student, TenantId? tenant = null)
    {
        host = ASubject(); teacher = ASubject(); student = ASubject();
        var occ = ActOccurrence.Open(tenant ?? Tenant, SlotId.New(), host, DateTimeOffset.UtcNow);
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

    // #2598 — the recap row counted BOOKINGS (out of Scheduling) and so read «Присутні ✓ 0» to a student
    // standing in the act it was asking them to reflect on. The act counts its own present students.
    [Fact]
    public async Task Inbox_CountsStudentsPresentInTheAct_NotTheTeacherAndNotTheAbsent()
    {
        var repo = new FakeActOccurrenceRepository();
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.RecordStudentPresent(ASubject(), host, CommitKind.Booked);
        occ.RecordStudentPresent(ASubject(), host, CommitKind.Booked);
        // Someone who was expected and never arrived is not an attendee.
        occ.RecordPartNotFulfilled(ActRole.Student, ASubject());
        occ.Seal(AlwaysAssembled);
        await repo.AddAsync(occ, CancellationToken.None);

        var inbox = await new GetOccurrencesAwaitingReflectionQueryHandler(repo).HandleAsync(
            new GetOccurrencesAwaitingReflectionQuery(Tenant, student, occ.SealedAt!.Value), CancellationToken.None);

        Assert.Equal(3, Assert.Single(inbox).StudentsPresent);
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
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow);
        await repo.AddAsync(occ, CancellationToken.None);

        var command = new RecordPartNotFulfilledCommand(Tenant, occ.Id, ActRole.Teacher, PastStart);
        await new RecordPartNotFulfilledHandler(repo).HandleAsync(command, CancellationToken.None);

        Assert.Single(occ.Parts, p => p.Role == ActRole.Teacher && p.Fulfilment == PartFulfilment.NotFulfilled);
    }

    [Fact]
    public async Task RecordPartNotFulfilled_BeforeWindow_Throws()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow);
        await repo.AddAsync(occ, CancellationToken.None);

        var command = new RecordPartNotFulfilledCommand(Tenant, occ.Id, ActRole.Teacher, FutureStart);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RecordPartNotFulfilledHandler(repo).HandleAsync(command, CancellationToken.None));

        Assert.Equal("attendance.window_not_expired", ex.Message);
    }
}

// #2093 — OpenActOccurrenceCommand denormalizes ScheduleSlot.Discipline onto the new occurrence.
public sealed class OpenActOccurrenceHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    [Fact]
    public async Task Open_WithDiscipline_StoresItOnTheOccurrence()
    {
        var repo = new FakeActOccurrenceRepository();
        var handler = new OpenActOccurrenceHandler(repo);
        var slotId = SlotId.New();

        var result = await handler.HandleAsync(
            new OpenActOccurrenceCommand(Tenant, slotId, ASubject(), DateTimeOffset.UtcNow, "Ashtanga Mysore"), CancellationToken.None);

        var stored = await repo.FindBySlotAsync(slotId, Tenant, CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal(result.OccurrenceId, stored!.Id.Value);
        Assert.Equal("Ashtanga Mysore", stored.Discipline);
    }

    [Fact]
    public async Task Open_WithoutDiscipline_StoresNull()
    {
        var repo = new FakeActOccurrenceRepository();
        var handler = new OpenActOccurrenceHandler(repo);
        var slotId = SlotId.New();

        await handler.HandleAsync(new OpenActOccurrenceCommand(Tenant, slotId, ASubject(), DateTimeOffset.UtcNow), CancellationToken.None);

        var stored = await repo.FindBySlotAsync(slotId, Tenant, CancellationToken.None);
        Assert.Null(stored!.Discipline);
    }

    // #2278 — roster pre-population: ExpectedTeacher/ExpectedStudents become Pending parts at Open time.
    [Fact]
    public async Task Open_WithExpectedTeacherAndStudents_PopulatesPendingParts()
    {
        var repo = new FakeActOccurrenceRepository();
        var handler = new OpenActOccurrenceHandler(repo);
        var slotId = SlotId.New();
        var teacher = ASubject();
        var students = new[] { ASubject(), ASubject() };

        await handler.HandleAsync(
            new OpenActOccurrenceCommand(Tenant, slotId, ASubject(), DateTimeOffset.UtcNow, ExpectedTeacher: teacher, ExpectedStudents: students),
            CancellationToken.None);

        var stored = await repo.FindBySlotAsync(slotId, Tenant, CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Single(stored!.Parts, p => p.Role == ActRole.Teacher && p.Subject == teacher && p.Fulfilment == PartFulfilment.Pending);
        Assert.Equal(2, stored.Parts.Count(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Pending));
        foreach (var student in students)
            Assert.Single(stored.Parts, p => p.Role == ActRole.Student && p.Subject == student);
    }

    [Fact]
    public async Task Open_WithoutExpectedRoster_OnlyLaysHostPart()
    {
        var repo = new FakeActOccurrenceRepository();
        var handler = new OpenActOccurrenceHandler(repo);
        var slotId = SlotId.New();

        await handler.HandleAsync(new OpenActOccurrenceCommand(Tenant, slotId, ASubject(), DateTimeOffset.UtcNow), CancellationToken.None);

        var stored = await repo.FindBySlotAsync(slotId, Tenant, CancellationToken.None);
        Assert.Single(stored!.Parts);
    }
}

// #2278 — the occurrence + parts read model for the class-conduct roster sheet.
public sealed class GetActOccurrenceQueryHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    [Fact]
    public async Task HandleAsync_ReturnsOccurrenceAndParts()
    {
        var repo = new FakeActOccurrenceRepository();
        var host = ASubject();
        var slotId = SlotId.New();
        await new OpenActOccurrenceHandler(repo).HandleAsync(new OpenActOccurrenceCommand(Tenant, slotId, host, DateTimeOffset.UtcNow), CancellationToken.None);
        var occurrence = await repo.FindBySlotAsync(slotId, Tenant, CancellationToken.None);

        var handler = new GetActOccurrenceQueryHandler(repo);
        var result = await handler.HandleAsync(new GetActOccurrenceQuery(Tenant, occurrence!.Id), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(occurrence.Id.Value, result!.OccurrenceId);
        Assert.Equal(OccurrenceStatus.Open, result.Status);
        Assert.Single(result.Parts, p => p.Role == ActRole.Host && p.Subject == host.Opaque && p.Fulfilment == PartFulfilment.Present);
    }

    [Fact]
    public async Task HandleAsync_WhenNotFound_ReturnsNull()
    {
        var repo = new FakeActOccurrenceRepository();
        var handler = new GetActOccurrenceQueryHandler(repo);

        var result = await handler.HandleAsync(new GetActOccurrenceQuery(Tenant, ActOccurrenceId.New()), CancellationToken.None);

        Assert.Null(result);
    }
}

// #2093 — feeds the aura's proportional-by-event-count blend (ProfileHeroClient.Blend).
public sealed class DisciplinePracticeDistributionQueryHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    private sealed class AlwaysAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
    private static readonly IPresenceProof Assembled = new AlwaysAssembledStub();

    private static ActOccurrence SealedWithDiscipline(
        TrustSubjectRef host, TrustSubjectRef teacher, TrustSubjectRef student, string? discipline)
    {
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), host, DateTimeOffset.UtcNow, discipline);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.Seal(Assembled);
        return occ;
    }

    [Fact]
    public async Task Conducted_GroupsSealedPresentOccurrences_ByDiscipline()
    {
        var repo = new FakeActOccurrenceRepository();
        var teacher = ASubject();
        await repo.AddAsync(SealedWithDiscipline(ASubject(), teacher, ASubject(), "Ashtanga"), CancellationToken.None);
        await repo.AddAsync(SealedWithDiscipline(ASubject(), teacher, ASubject(), "Ashtanga"), CancellationToken.None);
        await repo.AddAsync(SealedWithDiscipline(ASubject(), teacher, ASubject(), "Yin"), CancellationToken.None);

        var handler = new GetConductedDisciplineDistributionQueryHandler(repo);
        var distribution = await handler.HandleAsync(new GetConductedDisciplineDistributionQuery(teacher), CancellationToken.None);

        Assert.Equal(2, distribution["Ashtanga"]);
        Assert.Equal(1, distribution["Yin"]);
    }

    [Fact]
    public async Task Conducted_ExcludesOccurrencesWithNoDiscipline()
    {
        var repo = new FakeActOccurrenceRepository();
        var teacher = ASubject();
        await repo.AddAsync(SealedWithDiscipline(ASubject(), teacher, ASubject(), null), CancellationToken.None);

        var handler = new GetConductedDisciplineDistributionQueryHandler(repo);
        var distribution = await handler.HandleAsync(new GetConductedDisciplineDistributionQuery(teacher), CancellationToken.None);

        Assert.Empty(distribution);
    }

    [Fact]
    public async Task Conducted_ExcludesStudentRole()
    {
        var repo = new FakeActOccurrenceRepository();
        var student = ASubject();
        await repo.AddAsync(SealedWithDiscipline(ASubject(), ASubject(), student, "Ashtanga"), CancellationToken.None);

        var handler = new GetConductedDisciplineDistributionQueryHandler(repo);
        var distribution = await handler.HandleAsync(new GetConductedDisciplineDistributionQuery(student), CancellationToken.None);

        Assert.Empty(distribution);
    }

    [Fact]
    public async Task Attended_GroupsSealedPresentOccurrences_ByDiscipline_ForStudentRoleOnly()
    {
        var repo = new FakeActOccurrenceRepository();
        var student = ASubject();
        await repo.AddAsync(SealedWithDiscipline(ASubject(), ASubject(), student, "Hatha"), CancellationToken.None);
        await repo.AddAsync(SealedWithDiscipline(ASubject(), ASubject(), student, "Hatha"), CancellationToken.None);
        await repo.AddAsync(SealedWithDiscipline(ASubject(), ASubject(), student, "Yin"), CancellationToken.None);

        var handler = new GetAttendedDisciplineDistributionQueryHandler(repo);
        var distribution = await handler.HandleAsync(new GetAttendedDisciplineDistributionQuery(student), CancellationToken.None);

        Assert.Equal(2, distribution["Hatha"]);
        Assert.Equal(1, distribution["Yin"]);
    }

    [Fact]
    public async Task Attended_IsPartitionedBySubject_NotTenant()
    {
        var repo = new FakeActOccurrenceRepository();
        var student = ASubject();
        await repo.AddAsync(SealedWithDiscipline(ASubject(), ASubject(), student, "Hatha"), CancellationToken.None);
        await repo.AddAsync(SealedWithDiscipline(ASubject(), ASubject(), ASubject(), "Hatha"), CancellationToken.None);

        var handler = new GetAttendedDisciplineDistributionQueryHandler(repo);
        var distribution = await handler.HandleAsync(new GetAttendedDisciplineDistributionQuery(student), CancellationToken.None);

        Assert.Equal(1, distribution["Hatha"]);
    }
}

// DEC-059 — the system-issued Seal trigger (OccurrenceTimeoutService's fallback).
// #3120 — records what a seal handed to consumption. A fake that merely swallowed the call would let
// "consumption is wired" pass while nothing is ever spent, which is the defect being closed here.
internal sealed class RecordingConsumptionPort : ISealedVisitConsumptionPort
{
    public int Calls { get; private set; }
    public Guid SlotId { get; private set; }
    public List<SealedPresence> Present { get; } = [];

    public Task ConsumeAsync(TenantId tenantId, Guid slotId, IReadOnlyList<SealedPresence> present, CancellationToken cancellationToken)
    {
        Calls++;
        SlotId = slotId;
        Present.AddRange(present);
        return Task.CompletedTask;
    }
}

internal sealed class RecordingClosedNotificationPort : IClassClosedNotificationPort
{
    public int Calls { get; private set; }
    public List<Guid> ParticipantActorIds { get; } = [];

    public Task NotifyClosedAsync(TenantId tenantId, Guid occurrenceId, IReadOnlyList<Guid> participantActorIds, CancellationToken cancellationToken)
    {
        Calls++;
        ParticipantActorIds.AddRange(participantActorIds);
        return Task.CompletedTask;
    }
}


public sealed class TimeoutSealActOccurrenceHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    private sealed class AlwaysAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
    private static readonly IPresenceProof Assembled = new AlwaysAssembledStub();

    [Fact]
    public async Task Timeout_ResolvesPendingParts_ThenSeals()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, ASubject());
        await repo.AddAsync(occ, CancellationToken.None);

        var handler = new TimeoutSealActOccurrenceHandler(repo, Assembled, new RecordingConsumptionPort(), new RecordingClosedNotificationPort());
        await handler.HandleAsync(new TimeoutSealActOccurrenceCommand(Tenant, occ.Id), CancellationToken.None);

        Assert.Equal(OccurrenceStatus.Sealed, occ.Status);
        Assert.DoesNotContain(occ.Parts, p => p.Fulfilment == PartFulfilment.Pending);
    }

    [Fact]
    public async Task Timeout_OccurrenceNotFound_Throws()
    {
        var repo = new FakeActOccurrenceRepository();
        var handler = new TimeoutSealActOccurrenceHandler(repo, Assembled, new RecordingConsumptionPort(), new RecordingClosedNotificationPort());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new TimeoutSealActOccurrenceCommand(Tenant, ActOccurrenceId.New()), CancellationToken.None));

        Assert.Equal("act.occurrence_not_found", ex.Message);
    }
}

// DEC-059 — feeds OccurrenceTimeoutService's sweep.
public sealed class FindOpenPastGraceAsyncTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    [Fact]
    public async Task ReturnsOnlyOpenOccurrencesAtOrBeforeCutoff()
    {
        var repo = new FakeActOccurrenceRepository();
        var overdue = ActOccurrence.Open(Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow);
        var recent = ActOccurrence.Open(Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow);
        await repo.AddAsync(overdue, CancellationToken.None);
        await repo.AddAsync(recent, CancellationToken.None);

        // overdue opened "now" too (Open() always stamps utcnow) — cutoff in the future catches both;
        // cutoff in the past catches neither. Use a future cutoff to prove the >= boundary is inclusive,
        // then a past cutoff to prove exclusion.
        var results = await repo.FindOpenPastGraceAsync(DateTimeOffset.UtcNow.AddMinutes(1), CancellationToken.None);
        Assert.Equal(2, results.Count);

        var none = await repo.FindOpenPastGraceAsync(DateTimeOffset.UtcNow.AddMinutes(-1), CancellationToken.None);
        Assert.Empty(none);
    }

    [Fact]
    public async Task ExcludesAlreadySealedOccurrences()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow);
        occ.Seal(new NeverAssembledStub());
        await repo.AddAsync(occ, CancellationToken.None);

        var results = await repo.FindOpenPastGraceAsync(DateTimeOffset.UtcNow.AddMinutes(1), CancellationToken.None);

        Assert.Empty(results);
    }

    // #3143 — the discriminating test the old one could not be: it seeded ExpectedEndAt == OpenedAt == now,
    // so it passed under EITHER anchor. This occurrence was OPENED just now (recent OpenedAt) but its class
    // ENDED 48h ago (ExpectedEndAt far past) — exactly the clock-driven shape #3142 creates. It is overdue
    // iff the grace is measured from ExpectedEndAt; an OpenedAt anchor would wrongly spare it.
    [Fact]
    public async Task AnchorsOnExpectedEndAt_NotOpenedAt()
    {
        var repo = new FakeActOccurrenceRepository();
        var justOpenedButLongEnded = ActOccurrence.Open(Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow.AddHours(-48));
        await repo.AddAsync(justOpenedButLongEnded, CancellationToken.None);

        var cutoff = DateTimeOffset.UtcNow.AddHours(-24); // DEC-059's end-time + 24h grace
        var overdue = await repo.FindOpenPastGraceAsync(cutoff, CancellationToken.None);
        Assert.Single(overdue);

        // A class whose end is still in the future is never overdue, whatever its OpenedAt.
        var future = ActOccurrence.Open(Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow.AddHours(48));
        await repo.AddAsync(future, CancellationToken.None);
        Assert.Single(await repo.FindOpenPastGraceAsync(cutoff, CancellationToken.None));
    }

    // A class that reached its end and advanced to Closing but was never sealed must still time out — or
    // it blocks the reflection inbox exactly as a stuck Open one would (#3143).
    [Fact]
    public async Task IncludesClosingOccurrences()
    {
        var repo = new FakeActOccurrenceRepository();
        var closing = ActOccurrence.Open(Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow.AddHours(-48));
        closing.AdvanceToClosing(DateTimeOffset.UtcNow); // now >= ExpectedEndAt, so it may close
        Assert.Equal(OccurrenceStatus.Closing, closing.Status);
        await repo.AddAsync(closing, CancellationToken.None);

        var overdue = await repo.FindOpenPastGraceAsync(DateTimeOffset.UtcNow.AddHours(-24), CancellationToken.None);

        Assert.Single(overdue);
    }

    private sealed class NeverAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.NotFulfilled([ActRole.Student]);
    }
}

// #2601 — the feed's door to the trust form. The student's own question ("what still wants an answer
// from me?") is asked of every studio at once, because a person is not owned by one.
public sealed class GetPendingReflectionsForSubjectQueryHandlerTests
{
    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    private static readonly IPresenceProof Assembled = new AlwaysAssembledStub();

    private static ActOccurrence SealedActAt(TenantId tenant, TrustSubjectRef student, out TrustSubjectRef teacher)
    {
        var host = ASubject();
        teacher = ASubject();
        var occ = ActOccurrence.Open(tenant, SlotId.New(), host, DateTimeOffset.UtcNow, "Pilates");
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.Seal(Assembled);
        return occ;
    }

    [Fact]
    public async Task Pending_SpansEveryStudioThePersonPractisesIn()
    {
        var repo = new FakeActOccurrenceRepository();
        var student = ASubject();
        await repo.AddAsync(SealedActAt(TenantId.New(), student, out _), CancellationToken.None);
        await repo.AddAsync(SealedActAt(TenantId.New(), student, out _), CancellationToken.None);

        var pending = await new GetPendingReflectionsForSubjectQueryHandler(repo).HandleAsync(
            new GetPendingReflectionsForSubjectQuery(student, DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.Equal(2, pending.Count);
        Assert.Equal(2, pending.Select(p => p.TenantId).Distinct().Count());
    }

    [Fact]
    public async Task Pending_DropsAnActTheStudentHasAlreadyAnswered()
    {
        var repo = new FakeActOccurrenceRepository();
        var student = ASubject();
        var now = DateTimeOffset.UtcNow;
        var occ = SealedActAt(TenantId.New(), student, out var teacher);
        await repo.AddAsync(occ, CancellationToken.None);

        var handler = new GetPendingReflectionsForSubjectQueryHandler(repo);
        Assert.Single(await handler.HandleAsync(new GetPendingReflectionsForSubjectQuery(student, now), CancellationToken.None));

        // Answer BOTH edges — the act has nothing left to ask, so it must stop asking.
        occ.IssueTrustSignal(student, teacher, ActRole.Teacher, TrustSentiment.Strengthened, now);
        var hostSubject = occ.Parts.First(p => p.Role == ActRole.Host).Subject!.Value;
        occ.IssueTrustSignal(student, hostSubject, ActRole.Host, TrustSentiment.Strengthened, now);

        Assert.Empty(await handler.HandleAsync(new GetPendingReflectionsForSubjectQuery(student, now), CancellationToken.None));
    }

    [Fact]
    public async Task Pending_DropsAnActWhoseReflectionWindowHasClosed()
    {
        var repo = new FakeActOccurrenceRepository();
        var student = ASubject();
        await repo.AddAsync(SealedActAt(TenantId.New(), student, out _), CancellationToken.None);

        var afterTheWindow = DateTimeOffset.UtcNow + ActOccurrence.ReflectionWindow + TimeSpan.FromMinutes(1);
        var pending = await new GetPendingReflectionsForSubjectQueryHandler(repo).HandleAsync(
            new GetPendingReflectionsForSubjectQuery(student, afterTheWindow), CancellationToken.None);

        Assert.Empty(pending);
    }

    [Fact]
    public async Task Pending_IsSelfOnly_SomeoneWhoWasNotThereIsAskedNothing()
    {
        var repo = new FakeActOccurrenceRepository();
        await repo.AddAsync(SealedActAt(TenantId.New(), ASubject(), out _), CancellationToken.None);

        var pending = await new GetPendingReflectionsForSubjectQueryHandler(repo).HandleAsync(
            new GetPendingReflectionsForSubjectQuery(ASubject(), DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.Empty(pending);
    }

    // A sealed act with a present host + present second student (so it assembled) and `timedOut` recorded
    // NotFulfilled by the timeout path. `timedOut` has no pending edges — but the closing form can still
    // raise their part (#3155), so the feed door must appear (#3161).
    private static ActOccurrence SealedWithTimedOutStudentFor(TenantId tenant, out TrustSubjectRef timedOut)
    {
        var host = ASubject();
        timedOut = ASubject();
        var present = ASubject();
        var occ = ActOccurrence.Open(tenant, SlotId.New(), host, DateTimeOffset.UtcNow, "Pilates");
        occ.ExpectPart(ActRole.Student, timedOut);
        occ.ExpectPart(ActRole.Student, present);
        occ.RecordStudentPresent(present, host, CommitKind.Booked);
        occ.ResolvePendingPartsAsNotFulfilled(); // timedOut → Timeout NotFulfilled
        occ.Seal(Assembled);
        return occ;
    }

    // #3161 — the whole point of the widening: a timed-out participant, who has no pending trust edges,
    // still gets the closing-form door in the feed.
    [Fact]
    public async Task Pending_SurfacesASelfAttestableTimedOutParticipant()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = SealedWithTimedOutStudentFor(TenantId.New(), out var timedOut);
        await repo.AddAsync(occ, CancellationToken.None);

        var pending = await new GetPendingReflectionsForSubjectQueryHandler(repo).HandleAsync(
            new GetPendingReflectionsForSubjectQuery(timedOut, DateTimeOffset.UtcNow), CancellationToken.None);

        var row = Assert.Single(pending);
        Assert.Equal(occ.Id.Value, row.OccurrenceId);
    }

    // The provenance line: a host-recorded no-show is the host's word (#3088) and is NOT self-correctable,
    // so it must NOT surface as a door — the control that proves the row above is provenance-gated, not
    // "any NotFulfilled part surfaces".
    [Fact]
    public async Task Pending_DoesNotSurfaceAHostRecordedNoShow()
    {
        var repo = new FakeActOccurrenceRepository();
        var host = ASubject();
        var noShow = ASubject();
        var present = ASubject();
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow, "Pilates");
        occ.ExpectPart(ActRole.Student, noShow);
        occ.ExpectPart(ActRole.Student, present);
        occ.RecordStudentPresent(present, host, CommitKind.Booked);
        occ.RecordPartNotFulfilled(ActRole.Student, noShow); // HOST provenance — final
        occ.Seal(Assembled);
        await repo.AddAsync(occ, CancellationToken.None);

        var pending = await new GetPendingReflectionsForSubjectQueryHandler(repo).HandleAsync(
            new GetPendingReflectionsForSubjectQuery(noShow, DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.Empty(pending);
    }

    // A present participant with edges still surfaces exactly as before — the widening added a door, it did
    // not move the existing one.
    [Fact]
    public async Task Pending_StillSurfacesAPresentParticipantWithEdges()
    {
        var repo = new FakeActOccurrenceRepository();
        var student = ASubject();
        await repo.AddAsync(SealedActAt(TenantId.New(), student, out _), CancellationToken.None);

        var pending = await new GetPendingReflectionsForSubjectQueryHandler(repo).HandleAsync(
            new GetPendingReflectionsForSubjectQuery(student, DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.Single(pending);
    }

    private sealed class AlwaysAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}

// #3120 — CONSUMPTION HAPPENS AT SEAL, ON BOTH SEAL PATHS.
//
// The bug this closes was a rule implemented at one entry point of two, and specifically the one nobody
// used. There are two seals — the host's and DEC-059's timeout — so every assertion here is made twice,
// once per path. A suite that only exercised the host seal would reproduce the defect it is guarding.
public sealed class SealedVisitConsumptionTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    private sealed class AlwaysAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
    private static readonly IPresenceProof Assembled = new AlwaysAssembledStub();

    private static (ActOccurrence Occurrence, TrustSubjectRef Present, SlotId Slot) AnOccurrenceWithOnePresentStudent()
    {
        var slot = SlotId.New();
        var host = ASubject();
        var student = ASubject();
        var occurrence = ActOccurrence.Open(Tenant, slot, host, DateTimeOffset.UtcNow);
        occurrence.ExpectPart(ActRole.Student, student);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        return (occurrence, student, slot);
    }

    [Fact]
    public async Task HostSeal_DrawsAVisitForEveryPresentStudent()
    {
        var (occurrence, student, slot) = AnOccurrenceWithOnePresentStudent();
        var repo = new FakeActOccurrenceRepository();
        await repo.AddAsync(occurrence, CancellationToken.None);
        var consumption = new RecordingConsumptionPort();

        await new SealActOccurrenceHandler(repo, Assembled, consumption, new RecordingClosedNotificationPort())
            .HandleAsync(new SealActOccurrenceCommand(Tenant, occurrence.Id), CancellationToken.None);

        Assert.Equal(1, consumption.Calls);
        Assert.Equal(slot.Value, consumption.SlotId);
        Assert.Equal(student, Assert.Single(consumption.Present).Subject);
    }

    // #3145 — sealing prompts every participant to the closing form. The present student AND the host both
    // have parts, so both are notified — including a timed-out participant would be too (they can still
    // self-attest, #3155), which is why the notification list is not the consumption list.
    [Fact]
    public async Task HostSeal_NotifiesEveryParticipantToTheClosingForm()
    {
        var (occurrence, student, _) = AnOccurrenceWithOnePresentStudent();
        var repo = new FakeActOccurrenceRepository();
        await repo.AddAsync(occurrence, CancellationToken.None);
        var notifications = new RecordingClosedNotificationPort();

        await new SealActOccurrenceHandler(repo, Assembled, new RecordingConsumptionPort(), notifications)
            .HandleAsync(new SealActOccurrenceCommand(Tenant, occurrence.Id), CancellationToken.None);

        Assert.Equal(1, notifications.Calls);
        Assert.Contains(student.Opaque, notifications.ParticipantActorIds); // the student
        Assert.Equal(2, notifications.ParticipantActorIds.Count);           // student + host
    }

    [Fact]
    public async Task TimeoutSeal_DrawsAVisitForEveryPresentStudent()
    {
        // The path nobody watches, and the one an optional dependency would have silently disabled.
        var (occurrence, student, slot) = AnOccurrenceWithOnePresentStudent();
        var repo = new FakeActOccurrenceRepository();
        await repo.AddAsync(occurrence, CancellationToken.None);
        var consumption = new RecordingConsumptionPort();

        await new TimeoutSealActOccurrenceHandler(repo, Assembled, consumption, new RecordingClosedNotificationPort())
            .HandleAsync(new TimeoutSealActOccurrenceCommand(Tenant, occurrence.Id), CancellationToken.None);

        Assert.Equal(1, consumption.Calls);
        Assert.Equal(slot.Value, consumption.SlotId);
        Assert.Equal(student, Assert.Single(consumption.Present).Subject);
    }

    [Fact]
    public async Task TheAttendanceIdIsThePartId_SoARedeliveryIsRefusedByTheUniqueIndex()
    {
        // Not decoration: #3099's unique index is on attendance_id, and Seal() already mints exactly this
        // value when it republishes AttendanceMarked. If consumption invented a fresh id per attempt, a
        // retry would draw a SECOND visit and the index would never see a duplicate to refuse.
        var (occurrence, student, _) = AnOccurrenceWithOnePresentStudent();
        var repo = new FakeActOccurrenceRepository();
        await repo.AddAsync(occurrence, CancellationToken.None);
        var consumption = new RecordingConsumptionPort();

        await new SealActOccurrenceHandler(repo, Assembled, consumption, new RecordingClosedNotificationPort())
            .HandleAsync(new SealActOccurrenceCommand(Tenant, occurrence.Id), CancellationToken.None);

        var expected = occurrence.Parts.Single(p => p.Subject == student).Id.Value;
        Assert.Equal(expected, Assert.Single(consumption.Present).AttendanceId);
    }

    [Fact]
    public async Task AStudentWhoWasNotMarkedPresent_IsNotCharged()
    {
        // At the timeout seal every still-Pending part becomes NotFulfilled. Nobody is charged on the
        // strength of silence — the whole reason the ruling put the spend at seal rather than at booking.
        var occurrence = ActOccurrence.Open(Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow);
        occurrence.ExpectPart(ActRole.Student, ASubject());
        var repo = new FakeActOccurrenceRepository();
        await repo.AddAsync(occurrence, CancellationToken.None);
        var consumption = new RecordingConsumptionPort();

        await new TimeoutSealActOccurrenceHandler(repo, Assembled, consumption, new RecordingClosedNotificationPort())
            .HandleAsync(new TimeoutSealActOccurrenceCommand(Tenant, occurrence.Id), CancellationToken.None);

        Assert.Empty(consumption.Present);
    }

    [Fact]
    public async Task TheHostAndTheTeacher_AreNotCharged()
    {
        // #2523 applied to money: you cannot attend the thing you are running. The host holds a part laid
        // by Open(), and a teacher marked present is running the class, not consuming a visit for it.
        var host = ASubject();
        var teacher = ASubject();
        var occurrence = ActOccurrence.Open(Tenant, SlotId.New(), host, DateTimeOffset.UtcNow);
        occurrence.ExpectPart(ActRole.Teacher, teacher);
        occurrence.RecordTeacherPresent(teacher, host);
        var repo = new FakeActOccurrenceRepository();
        await repo.AddAsync(occurrence, CancellationToken.None);
        var consumption = new RecordingConsumptionPort();

        await new SealActOccurrenceHandler(repo, Assembled, consumption, new RecordingClosedNotificationPort())
            .HandleAsync(new SealActOccurrenceCommand(Tenant, occurrence.Id), CancellationToken.None);

        Assert.Empty(consumption.Present);
    }
}

// #3142 — the clock-driven open command: idempotent, and lays the Host part Pending.
public sealed class OpenOccurrenceOnScheduleHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    [Fact]
    public async Task OpenOnSchedule_LaysHostPartPending()
    {
        var repo = new FakeActOccurrenceRepository();
        var slotId = SlotId.New();

        var result = await new OpenOccurrenceOnScheduleHandler(repo)
            .HandleAsync(new OpenOccurrenceOnScheduleCommand(Tenant, slotId, ASubject(), DateTimeOffset.UtcNow.AddHours(1)), CancellationToken.None);

        Assert.False(result.AlreadyOpen);
        var stored = await repo.FindBySlotAsync(slotId, Tenant, CancellationToken.None);
        Assert.Equal(PartFulfilment.Pending, Assert.Single(stored!.Parts, p => p.Role == ActRole.Host).Fulfilment);
    }

    // The whole reason it is a separate command: a sweep runs repeatedly over the same slots, so a second
    // call must NO-OP (AlreadyOpen=true), never throw act.occurrence_already_open the way the manual path
    // does. Control: exactly one occurrence exists after two calls, and the id is stable.
    [Fact]
    public async Task OpenOnSchedule_SecondCallForSameSlot_IsNoOp_NotAnError()
    {
        var repo = new FakeActOccurrenceRepository();
        var handler = new OpenOccurrenceOnScheduleHandler(repo);
        var slotId = SlotId.New();
        var end = DateTimeOffset.UtcNow.AddHours(1);

        var first = await handler.HandleAsync(new OpenOccurrenceOnScheduleCommand(Tenant, slotId, ASubject(), end), CancellationToken.None);
        var second = await handler.HandleAsync(new OpenOccurrenceOnScheduleCommand(Tenant, slotId, ASubject(), end), CancellationToken.None);

        // Idempotent: the second call returns the SAME occurrence (no new one created) and flags it, rather
        // than throwing. A duplicate Add would have minted a different id.
        Assert.False(first.AlreadyOpen);
        Assert.True(second.AlreadyOpen);
        Assert.Equal(first.OccurrenceId, second.OccurrenceId);
    }

    // A slot a host already opened manually (Host Present) must not be re-opened by the sweep — its Host
    // part stays Present, proving the sweep respected the existing occurrence rather than overwriting it.
    [Fact]
    public async Task OpenOnSchedule_OverAManuallyOpenedSlot_IsNoOp_AndLeavesHostPresent()
    {
        var repo = new FakeActOccurrenceRepository();
        var slotId = SlotId.New();
        await new OpenActOccurrenceHandler(repo)
            .HandleAsync(new OpenActOccurrenceCommand(Tenant, slotId, ASubject(), DateTimeOffset.UtcNow.AddHours(1)), CancellationToken.None);

        var result = await new OpenOccurrenceOnScheduleHandler(repo)
            .HandleAsync(new OpenOccurrenceOnScheduleCommand(Tenant, slotId, ASubject(), DateTimeOffset.UtcNow.AddHours(1)), CancellationToken.None);

        Assert.True(result.AlreadyOpen);
        var stored = await repo.FindBySlotAsync(slotId, Tenant, CancellationToken.None);
        Assert.Equal(PartFulfilment.Present, Assert.Single(stored!.Parts, p => p.Role == ActRole.Host).Fulfilment);
    }

    [Fact]
    public async Task OpenOnSchedule_WithExpectedRoster_PopulatesPendingParts()
    {
        var repo = new FakeActOccurrenceRepository();
        var slotId = SlotId.New();
        var teacher = ASubject();
        var students = new[] { ASubject(), ASubject() };

        await new OpenOccurrenceOnScheduleHandler(repo).HandleAsync(
            new OpenOccurrenceOnScheduleCommand(Tenant, slotId, ASubject(), DateTimeOffset.UtcNow.AddHours(1), ExpectedTeacher: teacher, ExpectedStudents: students),
            CancellationToken.None);

        var stored = await repo.FindBySlotAsync(slotId, Tenant, CancellationToken.None);
        Assert.Single(stored!.Parts, p => p.Role == ActRole.Teacher && p.Fulfilment == PartFulfilment.Pending);
        Assert.Equal(2, stored.Parts.Count(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Pending));
    }
}

// #3155 — the post-seal self-attest command wiring (the aggregate rules are covered in the domain suite).
public sealed class PostSealSelfAttestHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly IPresenceProof Assembled = new AssembledStub();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    private static ActOccurrence SealedWithTimedOutStudent(out TrustSubjectRef student)
    {
        var host = ASubject();
        student = ASubject();
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), host, DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, student);
        occ.ResolvePendingPartsAsNotFulfilled();
        occ.Seal(Assembled);
        return occ;
    }

    [Fact]
    public async Task SelfAttestAfterSeal_RaisesTheTimeoutPart_ToPresent()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = SealedWithTimedOutStudent(out var student);
        await repo.AddAsync(occ, CancellationToken.None);

        await new SelfAttestAfterSealHandler(repo, Assembled)
            .HandleAsync(new SelfAttestAfterSealCommand(Tenant, occ.Id, student), CancellationToken.None);

        Assert.Equal(PartFulfilment.Present, occ.Parts.Single(p => p.Subject == student).Fulfilment);
    }

    [Fact]
    public async Task JoinBySelfAttest_AddsAPresentStudentPart()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = SealedWithTimedOutStudent(out _);
        await repo.AddAsync(occ, CancellationToken.None);
        var newcomer = ASubject();

        await new JoinBySelfAttestHandler(repo, Assembled)
            .HandleAsync(new JoinBySelfAttestCommand(Tenant, occ.Id, newcomer), CancellationToken.None);

        Assert.Equal(PartFulfilment.Present, occ.Parts.Single(p => p.Subject == newcomer).Fulfilment);
    }

    private sealed class AssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
