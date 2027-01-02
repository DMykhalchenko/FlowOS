using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;
using static FlowOS.Tests.Unit.Attendance.Application.ConductTestSupport;

namespace FlowOS.Tests.Unit.Attendance.Application;

public sealed class AttendanceHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly BookingId Booking = BookingId.New();
    private static readonly ClientId Client = new(Guid.NewGuid());

    [Fact]
    public void MarkPresent_SetsPresentStatus()
    {
        var record = AttendanceRecord.Create(Tenant, Booking, Client);

        var changed = record.MarkPresent();

        Assert.True(changed);
        Assert.Equal(AttendanceStatus.Present, record.Status);
    }

    [Fact]
    public void MarkPresent_IsIdempotentOnRepeat()
    {
        var record = AttendanceRecord.Create(Tenant, Booking, Client);
        record.MarkPresent();

        var changed = record.MarkPresent();

        Assert.False(changed);
        Assert.Equal(AttendanceStatus.Present, record.Status);
    }

    [Fact]
    public void MarkNoShow_AfterPresent_Throws()
    {
        var record = AttendanceRecord.Create(Tenant, Booking, Client);
        record.MarkPresent();

        Assert.Throws<InvalidOperationException>(() => record.MarkNoShow());
    }

}

internal sealed class FakeActOccurrenceRepository : IActOccurrenceRepository
{
    private readonly List<ActOccurrence> _store = [];
    // #2595 — the act knows its studio, so a person who has no tenant can still reflect on it.
    public Task<TenantId?> FindTenantOfAsync(ActOccurrenceId id, CancellationToken ct)
        => Task.FromResult<TenantId?>(_store.FirstOrDefault(o => o.Id == id)?.TenantId);

    public Task<IReadOnlyDictionary<Guid, Guid>> FindSlotsOfPartsAsync(IReadOnlyCollection<Guid> partIds, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyDictionary<Guid, Guid>> FindSlotsOfAsync(IReadOnlyCollection<Guid> occurrenceIds, CancellationToken ct)
        => Task.FromResult<IReadOnlyDictionary<Guid, Guid>>(_store
            .Where(o => occurrenceIds.Contains(o.Id.Value))
            .ToDictionary(o => o.Id.Value, o => o.SlotId.Value));

    public Task<ActOccurrence?> FindAsync(ActOccurrenceId id, TenantId? tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(o => o.Id == id && o.TenantIdOrNull == tenantId));
    public Task<ActOccurrence?> FindBySlotAsync(SlotId slotId, TenantId? tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(o => o.SlotId == slotId && o.TenantIdOrNull == tenantId && o.Status != OccurrenceStatus.Moved));
    public Task<IReadOnlyDictionary<Guid, OccurrenceStatus>> FindStatusesBySlotIdsAsync(
        IReadOnlyCollection<SlotId> slotIds, TenantId? tenantId, CancellationToken ct)
        => Task.FromResult<IReadOnlyDictionary<Guid, OccurrenceStatus>>(_store
            .Where(o => o.TenantIdOrNull == tenantId && slotIds.Contains(o.SlotId) && o.Status != OccurrenceStatus.Moved)
            .ToDictionary(o => o.SlotId.Value, o => o.Status));
    public Task<ActOccurrence?> FindByPartAsync(ParticipantPartId partId, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(o => o.TenantId == tenantId && o.Parts.Any(p => p.Id == partId)));
    public Task<IReadOnlyList<ActOccurrence>> FindSealedWithinReflectionWindowAsync(TenantId tenantId, TrustSubjectRef self, DateTimeOffset now, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<ActOccurrence>>(_store
            .Where(o => o.TenantId == tenantId
                && o.Status == OccurrenceStatus.Sealed
                && o.SealedAt is not null
                && o.IsReflectionWindowOpen(now)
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
                && o.IsReflectionWindowOpen(now)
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
    // #4018
    public Task<IReadOnlyList<ActOccurrenceId>> ListSealedIdsAsync(DateTimeOffset sealedBefore, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<ActOccurrenceId>>(
            [.. _store.Where(o => o.Status == OccurrenceStatus.Sealed && o.SealedAt < sealedBefore).Select(o => o.Id)]);

    public Task<IReadOnlyList<ActOccurrence>> FindAllSealedWithDisciplineAsync(CancellationToken ct)
        => Task.FromResult<IReadOnlyList<ActOccurrence>>(_store
            .Where(o => o.Status == OccurrenceStatus.Sealed && o.Discipline is not null)
            .ToList());
    public Task<IReadOnlyList<SealedOccurrenceRef>> ListAttendedBySubjectAsync(TrustSubjectRef subject, int limit, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<SealedOccurrenceRef>>(_store
            .Where(o => o.Status == OccurrenceStatus.Sealed
                && o.Parts.Any(p => p.Subject == subject && p.Fulfilment == PartFulfilment.Present && p.Role == ActRole.Student))
            .OrderByDescending(o => o.SealedAt)
            .Take(limit)
            .Select(o => new SealedOccurrenceRef(o.SlotId.Value, o.TenantId.Value, o.SealedAt!.Value))
            .ToList());
    public Task<IReadOnlyList<StudentVisitRef>> ListStudentVisitsInTenantAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<StudentVisitRef>>(_store
            .Where(o => o.TenantIdOrNull == tenantId && o.Status == OccurrenceStatus.Sealed)
            .SelectMany(o => o.Parts
                .Where(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present && p.Subject.HasValue)
                .Select(p => new StudentVisitRef(p.Subject!.Value, o.SlotId.Value)))
            .ToList());
    public Task<IReadOnlyList<Guid>> ListAttendedSlotIdsBySubjectInTenantAsync(TenantId tenantId, TrustSubjectRef subject, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Guid>>(_store
            .Where(o => o.TenantIdOrNull == tenantId && o.Status == OccurrenceStatus.Sealed
                && o.Parts.Any(p => p.Subject == subject && p.Fulfilment == PartFulfilment.Present && p.Role == ActRole.Student))
            .Select(o => o.SlotId.Value)
            .Distinct()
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
                && o.AlarmHeldSinceUtc is null
                && o.ExpectedEndAt + o.AlarmHeldTotal <= cutoff)
            .Select(o => new OpenOccurrenceRef(o.Id.Value, o.TenantId.Value))
            .ToList());
    // #6092, DEC-137 §4 — mirrors the real repository query exactly: Open/Closing only.
    public Task<IReadOnlyList<ActOccurrence>> FindOpenOrClosingByParticipantSubjectAsync(TrustSubjectRef subject, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<ActOccurrence>>(_store
            .Where(o => (o.Status == OccurrenceStatus.Open || o.Status == OccurrenceStatus.Closing)
                && o.Parts.Any(p => p.Subject == subject))
            .ToList());

    public Task AddAsync(ActOccurrence occurrence, CancellationToken ct) { _store.Add(occurrence); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

    // Models the unique (tenant, slot) key: a rival opener that commits between the handler's read and its insert.
    public Func<ActOccurrence>? RivalCommitsBeforeInsert { get; set; }
    public Task<bool> TryAddAsync(ActOccurrence occurrence, CancellationToken ct)
    {
        if (RivalCommitsBeforeInsert is { } rival)
        {
            RivalCommitsBeforeInsert = null;
            _store.Add(rival());
        }
        if (_store.Any(o => o.SlotId == occurrence.SlotId && o.TenantIdOrNull == occurrence.TenantIdOrNull && o.Status != OccurrenceStatus.Moved))
            return Task.FromResult(false);
        _store.Add(occurrence);
        return Task.FromResult(true);
    }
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
        occ.SealOnTimeout(Assembled);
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

public sealed class RecordPartNotFulfilledHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly FixedTimeProvider Clock = FixedTimeProvider.At20260115;
    private static readonly DateTimeOffset PastStart = Clock.GetUtcNow().AddHours(-1);
    private static readonly DateTimeOffset FutureStart = Clock.GetUtcNow().AddMinutes(5);

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    [Fact]
    public async Task RecordPartNotFulfilled_AfterWindow_Succeeds()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow);
        await repo.AddAsync(occ, CancellationToken.None);

        var command = new RecordPartNotFulfilledCommand(Tenant, occ.Id, HostOf(occ), ActRole.Teacher, PastStart);
        await new RecordPartNotFulfilledHandler(repo, Clock).HandleAsync(command, CancellationToken.None);

        Assert.Single(occ.Parts, p => p.Role == ActRole.Teacher && p.Fulfilment == PartFulfilment.NotFulfilled);
    }

    [Fact]
    public async Task RecordPartNotFulfilled_BeforeWindow_Throws()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow);
        await repo.AddAsync(occ, CancellationToken.None);

        var command = new RecordPartNotFulfilledCommand(Tenant, occ.Id, HostOf(occ), ActRole.Teacher, FutureStart);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RecordPartNotFulfilledHandler(repo, Clock).HandleAsync(command, CancellationToken.None));

        Assert.Equal("attendance.window_not_expired", ex.Message);
    }
}

// #12719 — a class with no studio has an occurrence with no tenant; the conduct commands reach it with a null tenant and never cross over to a tenant's.
public sealed class StudioLessConductHandlerTests
{
    private static readonly DateTimeOffset ExpectedEnd = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private sealed class AssembledProof : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    [Fact]
    public async Task RecordStudentPresent_OnAStudioLessOccurrence_MarksThePerson()
    {
        var repo = new FakeActOccurrenceRepository();
        var teacher = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.Open(null, SlotId.New(), teacher, ExpectedEnd);
        await repo.AddAsync(occ, CancellationToken.None);

        await new RecordStudentPresentHandler(repo).HandleAsync(
            new RecordStudentPresentCommand(null, occ.Id, student, teacher, CommitKind.Booked), CancellationToken.None);

        Assert.Contains(occ.Parts, p => p.Role == ActRole.Student && p.Subject == student);
    }

    [Fact]
    public void Seal_ByTheTeacherOfAClassWithNoStudio_ConfirmsTheirOwnPresenceAndCloses()
    {
        var teacher = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(null, SlotId.New(), teacher, ExpectedEnd, conductor: teacher);

        occ.Seal(teacher, new AssembledProof(), ExpectedEnd);

        Assert.Equal(OccurrenceStatus.Sealed, occ.Status);
        Assert.Equal(PartFulfilment.Present, occ.Parts.Single(p => p.Role == ActRole.Host).Fulfilment);
    }

    [Fact]
    public void Seal_ByAnotherSubject_OfAClassWithNoStudio_IsRefused_AndTheTeacherPartIsLeftAlone()
    {
        var teacher = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(null, SlotId.New(), teacher, ExpectedEnd, conductor: teacher);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.Seal(ASubject(), new AssembledProof(), ExpectedEnd));

        Assert.Equal("act.not_conductor", ex.Message);
        Assert.Equal(PartFulfilment.Pending, occ.Parts.Single(p => p.Role == ActRole.Host).Fulfilment);
    }

    [Fact]
    public void Seal_ByTheHostOfAStudioClass_StillRefusesAPendingOwnPart()
    {
        var host = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, ExpectedEnd, conductor: host);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.Seal(host, new AssembledProof(), ExpectedEnd));

        Assert.Equal("act.cannot_seal_with_pending_parts", ex.Message);
    }

    [Fact]
    public async Task FindBySlot_NullTenant_DoesNotSeeATenantsOccurrence_AndTheTenantDoesNotSeeTheStudioLessOne()
    {
        var repo = new FakeActOccurrenceRepository();
        var slot = SlotId.New();
        var tenant = TenantId.New();
        await repo.AddAsync(ActOccurrence.Open(tenant, slot, ASubject(), ExpectedEnd), CancellationToken.None);
        var handler = new FindOccurrenceBySlotQueryHandler(repo);

        Assert.Null(await handler.HandleAsync(new FindOccurrenceBySlotQuery(null, slot), CancellationToken.None));

        var other = SlotId.New();
        var studioLess = ActOccurrence.Open(null, other, ASubject(), ExpectedEnd);
        await repo.AddAsync(studioLess, CancellationToken.None);
        Assert.Equal(studioLess.Id.Value, (await handler.HandleAsync(new FindOccurrenceBySlotQuery(null, other), CancellationToken.None))!.Value);
        Assert.Null(await handler.HandleAsync(new FindOccurrenceBySlotQuery(tenant, other), CancellationToken.None));
    }
}

// #2093 — OpenActOccurrenceCommand denormalizes ScheduleSlot.Discipline onto the new occurrence.
public sealed class OpenActOccurrenceHandlerTests
{
    private static readonly DateTimeOffset FixedExpectedEnd = new(2026, 10, 27, 13, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    // #8658 (M20) — the loser of a concurrent open meets the unique (tenant, slot) key at the insert, after its
    // own read found nothing; it must get the key the sequential second open gets, not an infrastructure exception.
    [Fact]
    public async Task Open_WhenARivalOpensTheSameSlotBetweenReadAndInsert_ThrowsAlreadyOpen()
    {
        var repo = new FakeActOccurrenceRepository();
        var slotId = SlotId.New();
        repo.RivalCommitsBeforeInsert = () => ActOccurrence.Open(Tenant, slotId, ASubject(), FixedExpectedEnd);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new OpenActOccurrenceHandler(repo)
            .HandleAsync(new OpenActOccurrenceCommand(Tenant, slotId, ASubject(), FixedExpectedEnd), CancellationToken.None));

        Assert.Equal("act.occurrence_already_open", ex.Message);
    }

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

    // #8065 (DEC-233 item 1) — OnlineJoined was consumed before the occurrence existed and declined quietly.
    [Fact]
    public async Task Open_WithOnlineJoin_SelfAttestsOnlyThatExpectedStudent()
    {
        var repo = new FakeActOccurrenceRepository();
        var handler = new OpenActOccurrenceHandler(repo);
        var slotId = SlotId.New();
        var joined = ASubject();
        var notJoined = ASubject();
        var joinedAt = DateTimeOffset.UtcNow.AddMinutes(-47);

        await handler.HandleAsync(
            new OpenActOccurrenceCommand(
                Tenant, slotId, ASubject(), DateTimeOffset.UtcNow, ExpectedStudents: [joined, notJoined],
                OnlineJoins: new Dictionary<TrustSubjectRef, DateTimeOffset> { [joined] = joinedAt, [ASubject()] = joinedAt }),
            CancellationToken.None);

        var stored = await repo.FindBySlotAsync(slotId, Tenant, CancellationToken.None);
        var attested = Assert.Single(stored!.Parts, p => p.Subject == joined);
        Assert.Equal(joinedAt, attested.SelfAttestedAt);
        Assert.Null(Assert.Single(stored.Parts, p => p.Subject == notJoined).SelfAttestedAt);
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

// #4018 — the source query for the one-time DisciplineMastery backfill.
public sealed class FindAllSealedWithDisciplineAsyncTests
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
        occ.SealOnTimeout(Assembled);
        return occ;
    }

    [Fact]
    public async Task ReturnsSealedOccurrences_WithTheirParts()
    {
        var repo = new FakeActOccurrenceRepository();
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occ = SealedWithDiscipline(host, teacher, student, "Ashtanga");
        await repo.AddAsync(occ, CancellationToken.None);

        var result = await repo.FindAllSealedWithDisciplineAsync(CancellationToken.None);

        var row = Assert.Single(result);
        Assert.Equal(occ.Id, row.Id);
        Assert.Equal("Ashtanga", row.Discipline);
        Assert.Equal(3, row.Parts.Count);
    }

    [Fact]
    public async Task ExcludesOccurrencesWithNoDiscipline()
    {
        var repo = new FakeActOccurrenceRepository();
        await repo.AddAsync(SealedWithDiscipline(ASubject(), ASubject(), ASubject(), null), CancellationToken.None);

        var result = await repo.FindAllSealedWithDisciplineAsync(CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task ExcludesOccurrencesNotYetSealed()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow, "Ashtanga");
        await repo.AddAsync(occ, CancellationToken.None);

        var result = await repo.FindAllSealedWithDisciplineAsync(CancellationToken.None);

        Assert.Empty(result);
    }
}

// DEC-059 — the system-issued Seal trigger (OccurrenceTimeoutService's fallback).
// #3120 — records what a seal handed to consumption. A fake that merely swallowed the call would let
// "consumption is wired" pass while nothing is ever spent, which is the defect being closed here.
internal sealed class RecordingConsumptionPort : ISealedVisitConsumptionPort
{
    public int Calls { get; private set; }
    public TenantId? Tenant { get; private set; }
    public Guid SlotId { get; private set; }
    public DateTimeOffset ClassEndedAt { get; private set; }
    public List<SealedPresence> Present { get; } = [];
    public List<FailedVisitDraw> Failures { get; } = [];

    public Task<IReadOnlyList<FailedVisitDraw>> ConsumeAsync(TenantId? tenantId, Guid slotId, DateTimeOffset classEndedAt, IReadOnlyList<SealedPresence> present, CancellationToken cancellationToken)
    {
        Calls++;
        Tenant = tenantId;
        SlotId = slotId;
        ClassEndedAt = classEndedAt;
        Present.AddRange(present);
        return Task.FromResult<IReadOnlyList<FailedVisitDraw>>(Failures);
    }
}

internal sealed class RecordingClosedNotificationPort : IClassClosedNotificationPort
{
    public int Calls { get; private set; }
    public TenantId? TenantId { get; private set; }
    public List<Guid> ParticipantActorIds { get; } = [];
    public Guid SlotId { get; private set; }

    public List<Guid> PresentActorIds { get; } = [];

    public Task NotifyClosedAsync(TenantId? tenantId, Guid occurrenceId, Guid slotId, IReadOnlyList<Guid> participantActorIds, IReadOnlyList<Guid> presentActorIds, CancellationToken cancellationToken)
    {
        Calls++;
        TenantId = tenantId;
        SlotId = slotId;
        ParticipantActorIds.AddRange(participantActorIds);
        PresentActorIds.AddRange(presentActorIds);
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

    // DEC-364 item 4 / DEC-366 — a studio-less class has no tenant to consume a visit in, so that is skipped; it is still told the class is closed
    // (the prompt goes to people, by actor, with no tenant). The control below is the same occurrence WITH a tenant, which reaches both ports.
    [Fact]
    // #12666 — the draw is still offered with no tenant: the teacher's own abonement is drawn there (DEC-417); a studio's never is.
    public async Task Timeout_OfAStudioLessOccurrence_Seals_OffersTheDrawWithNoTenant_AndStillNotifiesWithNoTenant()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = ActOccurrence.Open(null, SlotId.New(), ASubject(), DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, ASubject());
        await repo.AddAsync(occ, CancellationToken.None);
        var consumption = new RecordingConsumptionPort();
        var notification = new RecordingClosedNotificationPort();

        await new TimeoutSealActOccurrenceHandler(repo, Assembled, consumption, notification)
            .HandleAsync(new TimeoutSealActOccurrenceCommand(null, occ.Id), CancellationToken.None);

        Assert.Equal(OccurrenceStatus.Sealed, occ.Status);
        Assert.Equal(1, consumption.Calls);
        Assert.Null(consumption.Tenant);
        Assert.Equal(1, notification.Calls);
        Assert.Null(notification.TenantId);
    }

    // The control: the same occurrence WITH a tenant reaches both ports, so the zero above is the skip and not a port that never fires.
    [Fact]
    public async Task Timeout_OfATenantedOccurrence_CallsBothTenantBoundPorts()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, ASubject());
        await repo.AddAsync(occ, CancellationToken.None);
        var consumption = new RecordingConsumptionPort();
        var notification = new RecordingClosedNotificationPort();

        await new TimeoutSealActOccurrenceHandler(repo, Assembled, consumption, notification)
            .HandleAsync(new TimeoutSealActOccurrenceCommand(Tenant, occ.Id), CancellationToken.None);

        Assert.Equal(1, consumption.Calls);
        Assert.Equal(1, notification.Calls);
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
        occ.SealOnTimeout(new NeverAssembledStub());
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

    // #5722 — regression for the race between this query (feeding OccurrenceTimeoutService) and
    // UnclosedOccurrenceReminderSweeper's escalation stage, which anchors on the bare 24h GraceWindow.
    // An occurrence exactly at that mark must NOT yet be found by OccurrenceTimeoutPolicy.TimeoutCutoffWindow
    // — only once it clears the added EscalationHandoffBuffer does the timeout service's own cutoff reach it,
    // guaranteeing the escalation sweep always gets there first regardless of tick ordering.
    [Fact]
    public async Task TimeoutCutoffWindow_DoesNotYetReachAnOccurrenceOnlyAtTheEscalationMark()
    {
        var repo = new FakeActOccurrenceRepository();
        var atEscalationMark = ActOccurrence.Open(
            Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow - OccurrenceTimeoutPolicy.GraceWindow);
        await repo.AddAsync(atEscalationMark, CancellationToken.None);

        var timeoutCutoff = DateTimeOffset.UtcNow - OccurrenceTimeoutPolicy.TimeoutCutoffWindow;
        Assert.Empty(await repo.FindOpenPastGraceAsync(timeoutCutoff, CancellationToken.None));

        // Past the handoff buffer too, the timeout service's own cutoff finally reaches it.
        var pastTheBuffer = ActOccurrence.Open(
            Tenant, SlotId.New(), ASubject(), DateTimeOffset.UtcNow - OccurrenceTimeoutPolicy.TimeoutCutoffWindow - TimeSpan.FromMinutes(1));
        await repo.AddAsync(pastTheBuffer, CancellationToken.None);

        Assert.Single(await repo.FindOpenPastGraceAsync(timeoutCutoff, CancellationToken.None));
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
        occ.SealOnTimeout(Assembled);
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

    // #13699 — «Ні» creates no signal (D20-T5), and it still ends the question. The other participants are asked as before.
    [Fact]
    public async Task Pending_DropsAnActThePersonFinishedWithoutASignal()
    {
        var repo = new FakeActOccurrenceRepository();
        var student = ASubject();
        var tenant = TenantId.New();
        var occ = SealedActAt(tenant, student, out var teacher);
        await repo.AddAsync(occ, CancellationToken.None);
        var now = occ.SealedAt!.Value;

        await new FinishReflectionHandler(repo, new FixedTimeProvider(now))
            .HandleAsync(new FinishReflectionCommand(tenant, occ.Id, student), CancellationToken.None);

        var handler = new GetPendingReflectionsForSubjectQueryHandler(repo);
        Assert.Empty(await handler.HandleAsync(new GetPendingReflectionsForSubjectQuery(student, now), CancellationToken.None));
        Assert.Single(await handler.HandleAsync(new GetPendingReflectionsForSubjectQuery(teacher, now), CancellationToken.None));
        Assert.Empty(occ.IssuedSignals);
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
        occ.SealOnTimeout(Assembled);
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
        occ.RecordPartNotFulfilled(HostOf(occ), ActRole.Student, noShow); // HOST provenance — final
        occ.SealOnTimeout(Assembled);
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
            .HandleAsync(new SealActOccurrenceCommand(Tenant, occurrence.Id, HostOf(occurrence)), CancellationToken.None);

        Assert.Equal(1, consumption.Calls);
        Assert.Equal(slot.Value, consumption.SlotId);
        Assert.Equal(occurrence.ExpectedEndAt, consumption.ClassEndedAt); // #8656 — dated by the class, not by the seal
        Assert.Equal(student, Assert.Single(consumption.Present).Subject);
    }

    // #8656 — a draw that failed is recorded on the sealed occurrence, so the studio hears of it; the control is the same
    // seal with a port that reports no failure, which must record nothing.
    private static readonly DateTimeOffset FailedAt = new(2026, 10, 27, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task HostSeal_RecordsAVisitDrawFailedOnTheOccurrence_ForEachFailedDraw()
    {
        var (occurrence, _, _) = AnOccurrenceWithOnePresentStudent();
        var repo = new FakeActOccurrenceRepository();
        await repo.AddAsync(occurrence, CancellationToken.None);
        var consumption = new RecordingConsumptionPort();
        var attendanceId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        consumption.Failures.Add(new FailedVisitDraw(attendanceId, membershipId, "membership.expired", FailedAt));

        await new SealActOccurrenceHandler(repo, Assembled, consumption, new RecordingClosedNotificationPort())
            .HandleAsync(new SealActOccurrenceCommand(Tenant, occurrence.Id, HostOf(occurrence)), CancellationToken.None);

        var failed = Assert.Single(occurrence.DomainEvents.OfType<VisitDrawFailed>());
        Assert.Equal(attendanceId, failed.AttendanceId);
        Assert.Equal(membershipId, failed.MembershipId);
        Assert.Equal("membership.expired", failed.ReasonCode);
        Assert.Equal(Tenant, failed.TenantId);
    }

    [Fact]
    public async Task HostSeal_RecordsNothing_WhenEveryDrawSucceeded()
    {
        var (occurrence, _, _) = AnOccurrenceWithOnePresentStudent();
        var repo = new FakeActOccurrenceRepository();
        await repo.AddAsync(occurrence, CancellationToken.None);

        await new SealActOccurrenceHandler(repo, Assembled, new RecordingConsumptionPort(), new RecordingClosedNotificationPort())
            .HandleAsync(new SealActOccurrenceCommand(Tenant, occurrence.Id, HostOf(occurrence)), CancellationToken.None);

        Assert.Empty(occurrence.DomainEvents.OfType<VisitDrawFailed>());
    }

    [Fact]
    public async Task TimeoutSeal_RecordsAVisitDrawFailedOnTheOccurrence_ForEachFailedDraw()
    {
        var (occurrence, _, _) = AnOccurrenceWithOnePresentStudent();
        var repo = new FakeActOccurrenceRepository();
        await repo.AddAsync(occurrence, CancellationToken.None);
        var consumption = new RecordingConsumptionPort();
        consumption.Failures.Add(new FailedVisitDraw(Guid.NewGuid(), Guid.NewGuid(), FailedVisitDraw.Unknown, FailedAt));

        await new TimeoutSealActOccurrenceHandler(repo, Assembled, consumption, new RecordingClosedNotificationPort())
            .HandleAsync(new TimeoutSealActOccurrenceCommand(Tenant, occurrence.Id), CancellationToken.None);

        Assert.Equal(FailedVisitDraw.Unknown, Assert.Single(occurrence.DomainEvents.OfType<VisitDrawFailed>()).ReasonCode);
    }

    // #14057 — the teacher's own abonement is drawn at a class with no studio too, so its refused draw is recorded there.
    [Fact]
    public async Task TimeoutSeal_AtAClassWithNoStudio_RecordsTheFailedDraw()
    {
        var occurrence = ActOccurrence.Open(null, SlotId.New(), TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New()), FailedAt);
        var repo = new FakeActOccurrenceRepository();
        await repo.AddAsync(occurrence, CancellationToken.None);
        var consumption = new RecordingConsumptionPort();
        consumption.Failures.Add(new FailedVisitDraw(Guid.NewGuid(), Guid.NewGuid(), "membership.expired", FailedAt, TeachersAbonement: true));

        await new TimeoutSealActOccurrenceHandler(repo, Assembled, consumption, new RecordingClosedNotificationPort())
            .HandleAsync(new TimeoutSealActOccurrenceCommand(null, occurrence.Id), CancellationToken.None);

        Assert.True(Assert.Single(occurrence.DomainEvents.OfType<VisitDrawFailed>()).TeachersAbonement);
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
            .HandleAsync(new SealActOccurrenceCommand(Tenant, occurrence.Id, HostOf(occurrence)), CancellationToken.None);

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
        Assert.Equal(occurrence.ExpectedEndAt, consumption.ClassEndedAt); // #8656 — dated by the class, not by the seal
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
            .HandleAsync(new SealActOccurrenceCommand(Tenant, occurrence.Id, HostOf(occurrence)), CancellationToken.None);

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
            .HandleAsync(new SealActOccurrenceCommand(Tenant, occurrence.Id, HostOf(occurrence)), CancellationToken.None);

        Assert.Empty(consumption.Present);
    }
}

// #4378 — TrustEdgeEligibilityRaised had zero consumers: the events were raised but never returned to
// the Web-layer caller that must compose them into TrustLedger.AppendActEntry (inv 3 forbids doing this
// via the outbox — see TrustEligibilityLedgerComposer). These prove the handler side of the fix: the
// events raised on the aggregate reach the caller instead of being silently cleared by SaveChangesAsync.
public sealed class SealActOccurrenceHandlerTrustEligibilityTests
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
    public async Task Seal_ReturnsOneEligibilityPerEdge_ForAFullyAssembledClass()
    {
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occurrence = ActOccurrence.Open(Tenant, SlotId.New(), host, DateTimeOffset.UtcNow);
        occurrence.ExpectPart(ActRole.Teacher, teacher);
        occurrence.RecordTeacherPresent(teacher, host);
        occurrence.ExpectPart(ActRole.Student, student);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        var repo = new FakeActOccurrenceRepository();
        await repo.AddAsync(occurrence, CancellationToken.None);

        var result = await new SealActOccurrenceHandler(
                repo, Assembled, new RecordingConsumptionPort(), new RecordingClosedNotificationPort())
            .HandleAsync(new SealActOccurrenceCommand(Tenant, occurrence.Id, HostOf(occurrence)), CancellationToken.None);

        Assert.Equal(3, result.RaisedEligibilities.Count);
        Assert.Contains(result.RaisedEligibilities, e => e.From == student && e.To == teacher && e.EdgeKind == ActRole.Teacher);
        Assert.Contains(result.RaisedEligibilities, e => e.From == student && e.To == host && e.EdgeKind == ActRole.Host);
        Assert.Contains(result.RaisedEligibilities, e => e.From == teacher && e.To == host && e.EdgeKind == ActRole.Host);
    }
}

// #3142 — the clock-driven open command: idempotent, and lays the Host part Pending.
public sealed class OpenOccurrenceOnScheduleHandlerTests
{
    private static readonly DateTimeOffset FixedExpectedEnd = new(2026, 10, 27, 13, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    // #8658 (M20) — a sweep that loses the insert race to another opener is the same no-op as finding the
    // occurrence up front: AlreadyOpen with the winner's id, for a studio's class and for a studio-less one (DEC-364,
    // whose key is NULLS NOT DISTINCT).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OpenOnSchedule_WhenARivalOpensTheSameSlotBetweenReadAndInsert_ReturnsAlreadyOpenWithTheWinnersId(bool studioLess)
    {
        var repo = new FakeActOccurrenceRepository();
        var slotId = SlotId.New();
        TenantId? tenant = studioLess ? null : Tenant;
        var winner = ActOccurrence.OpenOnSchedule(tenant, slotId, ASubject(), FixedExpectedEnd);
        repo.RivalCommitsBeforeInsert = () => winner;

        var result = await new OpenOccurrenceOnScheduleHandler(repo)
            .HandleAsync(new OpenOccurrenceOnScheduleCommand(tenant, slotId, ASubject(), FixedExpectedEnd), CancellationToken.None);

        Assert.True(result.AlreadyOpen);
        Assert.Equal(winner.Id.Value, result.OccurrenceId);
    }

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
        occ.SealOnTimeout(Assembled);
        return occ;
    }

    [Fact]
    public async Task SelfAttestAfterSeal_RaisesTheTimeoutPart_ToPresent()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = SealedWithTimedOutStudent(out var student);
        await repo.AddAsync(occ, CancellationToken.None);

        await new SelfAttestAfterSealHandler(repo, Assembled, TimeProvider.System)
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

        await new JoinBySelfAttestHandler(repo, Assembled, TimeProvider.System)
            .HandleAsync(new JoinBySelfAttestCommand(Tenant, occ.Id, newcomer), CancellationToken.None);

        Assert.Equal(PartFulfilment.Present, occ.Parts.Single(p => p.Subject == newcomer).Fulfilment);
    }

    // #4378 — a late self-attest wakes eligibility edges too (RaiseEligibilitiesAfterPostSealPresence),
    // and those must reach the caller exactly like Seal's own eligibilities do.
    [Fact]
    public async Task SelfAttestAfterSeal_ReturnsTheEligibilityItWakes()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = SealedWithTimedOutStudent(out var student);
        var host = occ.Parts.Single(p => p.Role == ActRole.Host).Subject!.Value;
        await repo.AddAsync(occ, CancellationToken.None);

        var result = await new SelfAttestAfterSealHandler(repo, Assembled, TimeProvider.System)
            .HandleAsync(new SelfAttestAfterSealCommand(Tenant, occ.Id, student), CancellationToken.None);

        var eligibility = Assert.Single(result.RaisedEligibilities);
        Assert.Equal(student, eligibility.From);
        Assert.Equal(host, eligibility.To);
        Assert.Equal(ActRole.Host, eligibility.EdgeKind);
    }

    [Fact]
    public async Task JoinBySelfAttest_ReturnsTheEligibilityItWakes()
    {
        var repo = new FakeActOccurrenceRepository();
        var occ = SealedWithTimedOutStudent(out _);
        var host = occ.Parts.Single(p => p.Role == ActRole.Host).Subject!.Value;
        await repo.AddAsync(occ, CancellationToken.None);
        var newcomer = ASubject();

        var result = await new JoinBySelfAttestHandler(repo, Assembled, TimeProvider.System)
            .HandleAsync(new JoinBySelfAttestCommand(Tenant, occ.Id, newcomer), CancellationToken.None);

        var eligibility = Assert.Single(result.RaisedEligibilities);
        Assert.Equal(newcomer, eligibility.From);
        Assert.Equal(host, eligibility.To);
        Assert.Equal(ActRole.Host, eligibility.EdgeKind);
    }

    [Fact]
    public async Task SealActOccurrence_DoesNotMarkItsEdgesComposed_UntilTheCallerHasAppendedThem()
    {
        var repo = new FakeActOccurrenceRepository();
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), host, new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.Zero));
        occ.RecordTeacherPresent(teacher, host);
        await repo.AddAsync(occ, CancellationToken.None);

        var result = await new SealActOccurrenceHandler(repo, Assembled, new RecordingConsumptionPort(), new RecordingClosedNotificationPort())
            .HandleAsync(new SealActOccurrenceCommand(Tenant, occ.Id, host), CancellationToken.None);

        Assert.NotEmpty(result.RaisedEligibilities);
        Assert.Empty(occ.ComposedLedgerEdges);
        Assert.NotEmpty(occ.PendingLedgerEdges(Assembled));

        await new MarkLedgerEdgesComposedHandler(repo)
            .HandleAsync(new MarkLedgerEdgesComposedCommand(Tenant, occ.Id, result.RaisedEligibilities), CancellationToken.None);

        Assert.Equal(result.RaisedEligibilities.Count, occ.ComposedLedgerEdges.Count);
        Assert.Empty(occ.PendingLedgerEdges(Assembled));
    }

    [Fact]
    public async Task MarkLedgerEdgesComposed_OnAnUnknownOccurrence_IsRefused()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new MarkLedgerEdgesComposedHandler(new FakeActOccurrenceRepository())
            .HandleAsync(new MarkLedgerEdgesComposedCommand(Tenant, ActOccurrenceId.New(), []), CancellationToken.None));

        Assert.Equal("act.occurrence_not_found", ex.Message);
    }

    private sealed class AssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}

// #4068 — the walk-in corroboration command wiring (the aggregate rule is covered in the domain suite,
// #3256). This was the missing Web caller: CorroborateWalkInAfterSeal had zero callers in src/ before this.
public sealed class CorroborateWalkInAfterSealHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly IPresenceProof Assembled = new AssembledStub();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    [Fact]
    public async Task CorroborateWalkInAfterSeal_ActivatesTheDormantEdge()
    {
        var repo = new FakeActOccurrenceRepository();
        var host = ASubject();
        var occ = ActOccurrence.Open(Tenant, SlotId.New(), host, DateTimeOffset.UtcNow);
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);
        occ.SealOnTimeout(Assembled);
        await repo.AddAsync(occ, CancellationToken.None);

        // Dormant before the handler runs — the whole reason #4068 exists.
        Assert.Empty(occ.PendingReflectionEdgesFor(walkIn, occ.SealedAt!.Value));

        var result = await new CorroborateWalkInAfterSealHandler(repo, Assembled, TimeProvider.System)
            .HandleAsync(new CorroborateWalkInAfterSealCommand(Tenant, occ.Id, walkIn), CancellationToken.None);

        var part = occ.Parts.Single(p => p.Subject == walkIn);
        Assert.Equal(PresenceEvidence.Corroborated, part.Evidence);
        Assert.NotEmpty(occ.PendingReflectionEdgesFor(walkIn, occ.SealedAt!.Value));

        // #6366 — the withheld host edge is returned for the caller to compose. #8662 — it is NOT recorded as composed
        // by this handler: the caller marks it once the ledger append has taken it, so a failed append leaves it pending.
        var raised = Assert.Single(result.RaisedEligibilities);
        Assert.Equal((walkIn, host), (raised.From, raised.To));
        Assert.Contains(occ.PendingLedgerEdges(Assembled), e => e.From == walkIn && e.To == host);

        await new MarkLedgerEdgesComposedHandler(repo)
            .HandleAsync(new MarkLedgerEdgesComposedCommand(Tenant, occ.Id, result.RaisedEligibilities), CancellationToken.None);
        Assert.Empty(occ.PendingLedgerEdges(Assembled));
    }

    private sealed class AssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}

// DEC-147 — the conduct methods take the acting person; with no conductor named, the host conducts.
internal static class ConductTestSupport
{
    public static TrustSubjectRef HostOf(ActOccurrence occurrence) => occurrence.Parts.First(p => p.Role == ActRole.Host).Subject!.Value;
}

public sealed class GetOccurrenceSlotsQueryHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();

    private static TrustSubjectRef ASubject()
        => TrustSubjectRef.From(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());

    [Fact]
    public async Task ReturnsTheClassOfAnOccurrence_AndNothingForAnUnknownReference()
    {
        var repo = new FakeActOccurrenceRepository();
        var slot = SlotId.New();
        var inStudio = ActOccurrence.Open(Studio, slot, ASubject(), new DateTimeOffset(2026, 10, 29, 12, 0, 0, TimeSpan.Zero));
        await repo.AddAsync(inStudio, CancellationToken.None);
        var unknown = Guid.NewGuid();

        var result = await new GetOccurrenceSlotsQueryHandler(repo)
            .HandleAsync(new GetOccurrenceSlotsQuery([inStudio.Id.Value, unknown]), CancellationToken.None);

        Assert.Equal(slot.Value, result[inStudio.Id.Value]);
        Assert.False(result.ContainsKey(unknown));
    }

    [Fact]
    public async Task AnEmptyReferenceList_ReadsNothing()
    {
        var result = await new GetOccurrenceSlotsQueryHandler(new FakeActOccurrenceRepository())
            .HandleAsync(new GetOccurrenceSlotsQuery([]), CancellationToken.None);

        Assert.Empty(result);
    }
}
