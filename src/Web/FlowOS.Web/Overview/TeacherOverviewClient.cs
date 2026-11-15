// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Overview;

public interface ITeacherOverviewClient
{
    // ownSpaces: the spaces this person hosts (the page knows them). Only a person with an account has an actor id, so a leader without one — an instructor — can never be asked for an overview (DEC-254).
    Task<TeacherOverview> GetAsync(PlatformActorId teacher, IReadOnlyCollection<TenantId> ownSpaces, OverviewPeriod period, CancellationToken cancellationToken);
}

// DEC-269 (D25-T1…T3, K2): the overview of a teacher, composed in Web over the classes they lead or own across every organiser (Scheduling, already cut to what they may read), who was Present (Attendance, counts and,
// for their own classes only, the students), and the money paid to them (Payments, by payee). The boundary of D25-K2 holds twice: Scheduling returns a foreign studio's class as a date and a title and no places, so it
// cannot enter the fill; and the students are read only for the teacher's own classes, so a studio's roster never reaches a count of «нові учні».
//
// Like the space's, every read stands on its own — one that fails makes its section null — and runs in its own child scope, one after another (ADR-0014).
public sealed class TeacherOverviewClient : ITeacherOverviewClient
{
    private const int LookupChunk = 500;
    private static readonly DateTimeOffset BeginningOfHistory = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly StudioTime _studioTime;
    private readonly TimeProvider _clock;
    private readonly ILogger<TeacherOverviewClient> _logger;

    public TeacherOverviewClient(IServiceScopeFactory scopeFactory, StudioTime studioTime, TimeProvider clock, ILogger<TeacherOverviewClient> logger)
    {
        _scopeFactory = scopeFactory;
        _studioTime = studioTime;
        _clock = clock;
        _logger = logger;
    }

    // A class of the teacher that was closed, with where it was and whose money it is.
    private sealed record Held(LeaderClassDto Class, ClosedClass Closed);

    public async Task<TeacherOverview> GetAsync(
        PlatformActorId teacher, IReadOnlyCollection<TenantId> ownSpaces, OverviewPeriod period, CancellationToken cancellationToken)
    {
        var zone = _studioTime.Zone;
        var now = _clock.GetUtcNow();
        var (current, previous) = SpaceOverviewCalculator.Windows(period, now, zone);
        var weeksRange = SpaceOverviewCalculator.WeeksRange(period, current, zone);
        var spaces = ownSpaces.Select(s => s.Value).ToList();

        var from = new[] { previous.FromUtc, weeksRange.FromUtc }.Min();
        var to = new[] { current.ToUtc, weeksRange.ToUtc }.Max();
        var held = await ReadAsync("classes", () => ReadHeldAsync(teacher, spaces, from, to, now, zone, cancellationToken));

        var inCurrent = held?.Where(h => Within(h.Closed, current)).ToList();
        var inPrevious = held?.Where(h => Within(h.Closed, previous)).ToList();

        return new TeacherOverview(
            period, current, previous,
            Attendance: inCurrent is null ? null : new OverviewCount(inCurrent.Sum(h => h.Closed.Present), inPrevious!.Sum(h => h.Closed.Present)),
            Fill: inCurrent is null ? null : Ratio(inCurrent, inPrevious!),
            Income: await ReadAsync("income", () => ReadIncomeAsync(teacher, current, previous, cancellationToken)),
            NewStudents: await ReadAsync("students", () => ReadNewStudentsAsync(teacher, spaces, current, previous, now, cancellationToken)),
            Weeks: held is null ? null : SpaceOverviewCalculator.Weeks(weeksRange, held.Where(h => Within(h.Closed, weeksRange)).Select(h => h.Closed), now, zone),
            Places: inCurrent is null ? null : Places(inCurrent),
            HasClosedClass: held is null ? null : held.Count > 0);
    }

    private static OverviewRatio? Ratio(IReadOnlyCollection<Held> current, IReadOnlyCollection<Held> previous)
        => SpaceOverviewCalculator.Fill(current.Select(h => h.Closed)) is { } fill ? new OverviewRatio(fill, SpaceOverviewCalculator.Fill(previous.Select(h => h.Closed))) : null;

    private static bool Within(ClosedClass closed, OverviewRange range)
    {
        var day = DateOnly.FromDateTime(closed.LocalStart);
        return day >= range.FirstDay && day <= range.LastDay;
    }

    private static IReadOnlyList<TeacherPlaceRow> Places(IEnumerable<Held> held)
        => held
            .GroupBy(h => (h.Class.Place, h.Class.TenantId, h.Class.PaidTo))
            .Select(g => new TeacherPlaceRow(g.Key.Place, g.Key.TenantId, g.Key.PaidTo, g.Sum(h => h.Closed.Present)))
            .OrderByDescending(r => r.Attendance)
            .ToList();

    private async Task<IReadOnlyList<Held>> ReadHeldAsync(
        PlatformActorId teacher, IReadOnlyCollection<Guid> spaces, DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, TimeZoneInfo zone, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var classes = (await sp.GetRequiredService<GetLeaderClassesQueryHandler>()
            .HandleAsync(new GetLeaderClassesQuery(teacher, spaces, from, to), cancellationToken).ConfigureAwait(false))
            .Where(c => c.StartUtc <= now)
            .ToList();

        var present = await CountPresentAsync(sp, classes, cancellationToken).ConfigureAwait(false);
        return classes
            .Where(c => present.ContainsKey(c.SlotId))
            .Select(c => new Held(c, new ClosedClass(c.Title, TimeZoneInfo.ConvertTime(c.StartUtc, zone).DateTime, c.Capacity ?? 0, present[c.SlotId])))
            .ToList();
    }

    // Attendance is asked of one tenant at a time (a class with no studio is the null tenant): a slot id alone does not say whose occurrence it is.
    private static async Task<Dictionary<Guid, int>> CountPresentAsync(IServiceProvider sp, IEnumerable<LeaderClassDto> classes, CancellationToken cancellationToken)
    {
        var counter = sp.GetRequiredService<CountPresentStudentsBySlotsQueryHandler>();
        var present = new Dictionary<Guid, int>();
        foreach (var byTenant in classes.GroupBy(c => c.TenantId))
        {
            TenantId? tenant = byTenant.Key is { } id ? new TenantId(id) : null;
            foreach (var chunk in byTenant.Select(c => c.SlotId).Chunk(LookupChunk))
            {
                foreach (var (slotId, count) in await counter.HandleAsync(new CountPresentStudentsBySlotsQuery(tenant, chunk), cancellationToken).ConfigureAwait(false))
                    present[slotId] = count;
            }
        }

        return present;
    }

    private async Task<OverviewMoney> ReadIncomeAsync(PlatformActorId teacher, OverviewRange current, OverviewRange previous, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var received = scope.ServiceProvider.GetRequiredService<GetPayeeReceivedInWindowQueryHandler>();
        var payee = ConnectionOwner.Practitioner(teacher);

        var now = await received.HandleAsync(new GetPayeeReceivedInWindowQuery(payee, current.FromUtc, current.ToUtc), cancellationToken).ConfigureAwait(false);
        var before = await ReadAsync("income.previous", async () => (long?)await received.HandleAsync(new GetPayeeReceivedInWindowQuery(payee, previous.FromUtc, previous.ToUtc), cancellationToken));
        return new OverviewMoney(now, before);
    }

    // «Нові учні» of a teacher: the people whose FIRST visit to a class of the teacher's own — personal, in a space they host, or one they own anywhere — fell in the period, and of them those who have come twice. The classes of a
    // foreign studio are left out: who sits in a studio's roster is that studio's data, and the owner ruled that such a class gives the fact and nothing else (D25-K2). History is read once, whole, because «first» needs it.
    // Cost: one read of every class the teacher ever owned or led, plus its students, per overview. Fine at the sizes seen; if a teacher reaches tens of thousands of classes, cache the per-student first visit
    // (keyed by teacher, invalidated by OccurrenceSealed) instead of recomputing it here.
    private async Task<OverviewNewStudents> ReadNewStudentsAsync(
        PlatformActorId teacher, IReadOnlyCollection<Guid> spaces, OverviewRange current, OverviewRange previous, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var own = (await sp.GetRequiredService<GetLeaderClassesQueryHandler>()
            .HandleAsync(new GetLeaderClassesQuery(teacher, spaces, BeginningOfHistory, now), cancellationToken).ConfigureAwait(false))
            .Where(c => c.Place is not LeaderClassPlace.Studio || c.PaidTo is LeaderClassPaidTo.Leader)
            .ToList();
        var startOf = own.ToDictionary(c => c.SlotId, c => c.StartUtc);

        var lister = sp.GetRequiredService<ListPresentStudentsBySlotsQueryHandler>();
        var visits = new List<StudentVisitRef>();
        foreach (var byTenant in own.GroupBy(c => c.TenantId))
        {
            TenantId? tenant = byTenant.Key is { } id ? new TenantId(id) : null;
            foreach (var chunk in byTenant.Select(c => c.SlotId).Chunk(LookupChunk))
                visits.AddRange(await lister.HandleAsync(new ListPresentStudentsBySlotsQuery(tenant, chunk), cancellationToken).ConfigureAwait(false));
        }

        var perStudent = visits
            .GroupBy(v => v.Subject)
            .Select(g => (First: g.Min(v => startOf[v.SlotId]), Visits: g.Select(v => v.SlotId).Distinct().Count()))
            .ToList();

        var joined = perStudent.Where(s => s.First >= current.FromUtc && s.First < current.ToUtc).ToList();
        return new OverviewNewStudents(joined.Count, joined.Count(s => s.Visits >= 2), perStudent.Count(s => s.First >= previous.FromUtc && s.First < previous.ToUtc));
    }

    private async Task<T?> ReadAsync<T>(string section, Func<Task<T>> read)
    {
        try
        {
            return await read().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The overview of a teacher could not read {Section}; it is shown as unknown", section);
            return default;
        }
    }
}
