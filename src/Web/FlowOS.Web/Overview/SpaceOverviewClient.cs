// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.CRM;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Overview;

public interface ISpaceOverviewClient
{
    Task<SpaceOverview> GetAsync(TenantId tenant, OverviewPeriod period, CancellationToken cancellationToken);
}

// DEC-268 (D25-O1…O6, K1): the overview of a space, composed in Web over the modules that own each number — Scheduling (the classes and their places), Attendance (who was Present at a closed class), Payments (money received)
// and Leasing (rent Settled). Payments and Leasing are read here and never reference each other (D18-H5), and the rent is counted once: Settled charges only, by when they were settled.
//
// Every read stands on its own: one that fails costs its section and no more, and the section is then null — unknown, never a zero nobody measured. The reads run one after another, each in its own child scope
// (ADR-0014), so nothing races on one DbContext.
//
// The attendance is read from the closed classes, not from the event counters of EventRollup: a counter only goes up (a mark taken back, a correction after the seal) and counts the teacher's presence beside the students',
// while «присутні, без скасованих» is the Students marked Present at a class that was sealed. The weeks, the fill and the new-student numbers read the same classes.
public sealed class SpaceOverviewClient : ISpaceOverviewClient
{
    private const int LookupChunk = 500;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ICrmAdminClient _crm;
    private readonly IClientVisitsClient _visits;
    private readonly StudioTime _studioTime;
    private readonly TimeProvider _clock;
    private readonly ILogger<SpaceOverviewClient> _logger;

    public SpaceOverviewClient(
        IServiceScopeFactory scopeFactory, ICrmAdminClient crm, IClientVisitsClient visits, StudioTime studioTime, TimeProvider clock, ILogger<SpaceOverviewClient> logger)
    {
        _scopeFactory = scopeFactory;
        _crm = crm;
        _visits = visits;
        _studioTime = studioTime;
        _clock = clock;
        _logger = logger;
    }

    public async Task<SpaceOverview> GetAsync(TenantId tenant, OverviewPeriod period, CancellationToken cancellationToken)
    {
        var zone = _studioTime.Zone;
        var now = _clock.GetUtcNow();
        var (current, previous) = SpaceOverviewCalculator.Windows(period, now, zone);
        var weeksRange = SpaceOverviewCalculator.WeeksRange(period, current, zone);

        // One read of the classes covers all three windows: the period, the one before it, and the weeks the bars draw.
        var from = new[] { previous.FromUtc, weeksRange.FromUtc }.Min();
        var to = new[] { current.ToUtc, weeksRange.ToUtc }.Max();
        var closed = await ReadAsync("classes", () => ReadClosedClassesAsync(tenant, from, to, now, zone, cancellationToken));

        var inCurrent = closed?.Where(c => Within(c, current, zone)).ToList();
        var inPrevious = closed?.Where(c => Within(c, previous, zone)).ToList();

        return new SpaceOverview(
            period, current, previous,
            Attendance: inCurrent is null ? null : new OverviewCount(inCurrent.Sum(c => c.Present), inPrevious!.Sum(c => c.Present)),
            Fill: inCurrent is null ? null : Ratio(inCurrent, inPrevious!),
            Income: await ReadAsync("income", () => ReadIncomeAsync(tenant, current, previous, cancellationToken)),
            NewStudents: await ReadAsync("students", () => ReadNewStudentsAsync(tenant, current, previous, cancellationToken)),
            Weeks: closed is null ? null : SpaceOverviewCalculator.Weeks(weeksRange, closed.Where(c => Within(c, weeksRange, zone)), now, zone),
            Classes: inCurrent is null ? null : SpaceOverviewCalculator.ClassRows(inCurrent),
            HasClosedClass: closed is null ? null : closed.Count > 0);
    }

    private static OverviewRatio? Ratio(IReadOnlyCollection<ClosedClass> current, IReadOnlyCollection<ClosedClass> previous)
        => SpaceOverviewCalculator.Fill(current) is { } fill ? new OverviewRatio(fill, SpaceOverviewCalculator.Fill(previous)) : null;

    private static bool Within(ClosedClass held, OverviewRange range, TimeZoneInfo zone)
    {
        var day = DateOnly.FromDateTime(held.LocalStart);
        return day >= range.FirstDay && day <= range.LastDay;
    }

    // The classes of the space that started in the window, were not cancelled, and were closed — an occurrence was opened and sealed for them. A class that is booked but not closed has no attendance to count yet.
    private async Task<IReadOnlyList<ClosedClass>> ReadClosedClassesAsync(
        TenantId tenant, DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, TimeZoneInfo zone, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var slots = await sp.GetRequiredService<GetTenantSlotsInWindowQueryHandler>()
            .HandleAsync(new GetTenantSlotsInWindowQuery(tenant, from, to.AddTicks(-1)), cancellationToken).ConfigureAwait(false);

        // #7673 (R3c, F14) — a confidential class is out of the breakdown and of everything beside it: with it in, the total minus the others is its number.
        var started = slots
            .Where(s => !s.Confidential)
            .Where(s => s.StartUtc >= from && s.StartUtc < to && s.StartUtc <= now && s.Status != nameof(Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.Cancelled))
            .ToList();

        var present = new Dictionary<Guid, int>();
        var counter = sp.GetRequiredService<CountPresentStudentsBySlotsQueryHandler>();
        foreach (var chunk in started.Select(s => s.Id).Chunk(LookupChunk))
        {
            foreach (var (slotId, count) in await counter.HandleAsync(new CountPresentStudentsBySlotsQuery(tenant, chunk), cancellationToken).ConfigureAwait(false))
                present[slotId] = count;
        }

        return started
            .Where(s => present.ContainsKey(s.Id))
            .Select(s => new ClosedClass(s.Title, TimeZoneInfo.ConvertTime(s.StartUtc, zone).DateTime, s.Capacity, present[s.Id]))
            .ToList();
    }

    private async Task<OverviewIncome> ReadIncomeAsync(TenantId tenant, OverviewRange current, OverviewRange previous, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var received = sp.GetRequiredService<GetTenantReceivedInWindowQueryHandler>();
        var rent = sp.GetRequiredService<SumRentSettledForLandlordHandler>();

        var students = await ReadAsync("income.students", async () => (long?)await received.HandleAsync(new GetTenantReceivedInWindowQuery(tenant, current.FromUtc, current.ToUtc), cancellationToken));
        var rented = await ReadAsync("income.rent", async () => (long?)await rent.HandleAsync(new SumRentSettledForLandlordQuery(tenant, current.FromUtc, current.ToUtc), cancellationToken));
        var before = await ReadAsync("income.previous.students", async () => (long?)await received.HandleAsync(new GetTenantReceivedInWindowQuery(tenant, previous.FromUtc, previous.ToUtc), cancellationToken));
        var beforeRent = await ReadAsync("income.previous.rent", async () => (long?)await rent.HandleAsync(new SumRentSettledForLandlordQuery(tenant, previous.FromUtc, previous.ToUtc), cancellationToken));

        return new OverviewIncome(students, rented, before is { } a && beforeRent is { } b ? a + b : null);
    }

    // «Нові учні»: the clients who joined in the period, and of them the ones who have come to a second class. A visit count is the whole of a student's history here, not only the period's: coming back is the fact.
    private async Task<OverviewNewStudents> ReadNewStudentsAsync(TenantId tenant, OverviewRange current, OverviewRange previous, CancellationToken cancellationToken)
    {
        var joined = await _crm.GetJoinedInWindowAsync(tenant, current.FromUtc, current.ToUtc.AddTicks(-1), cancellationToken).ConfigureAwait(false);
        var returned = 0;
        if (joined.Count > 0)
        {
            var summaries = await _visits.GetSummariesAsync(tenant, joined, cancellationToken).ConfigureAwait(false);
            returned = summaries.Values.Count(s => s.Visits >= 2);
        }

        var before = await ReadAsync("students.previous", async () => (int?)(await _crm.GetJoinedInWindowAsync(tenant, previous.FromUtc, previous.ToUtc.AddTicks(-1), cancellationToken).ConfigureAwait(false)).Count);
        return new OverviewNewStudents(joined.Count, returned, before);
    }

    private async Task<T?> ReadAsync<T>(string section, Func<Task<T>> read)
    {
        try
        {
            return await read().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The overview of a space could not read {Section}; it is shown as unknown", section);
            return default;
        }
    }
}
