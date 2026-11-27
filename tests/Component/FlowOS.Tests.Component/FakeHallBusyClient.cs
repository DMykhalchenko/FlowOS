// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Leasing;

namespace FlowOS.Tests.Component;

// The busy stretches of a hall for the time picker (D47-P3, #10828 layer 3d-3): nothing is taken unless a test says so, and every ask is recorded so a test can say what was asked, and what was not.
internal sealed class FakeHallBusyClient : IHallBusyClient
{
    private readonly Dictionary<DateOnly, IReadOnlyList<HallBusySpan>> _byDay = [];

    public List<(Guid Hall, DateOnly Day, Guid? Excluded)> Asked { get; } = [];

    public bool Throws { get; set; }

    // What is taken on every day not named by Take: as a time of day, so a test need not know which date the wizard opened on.
    private (TimeOnly From, TimeOnly To, string? Title)[] _everyDay = [];

    public void Take(DateOnly day, params HallBusySpan[] spans) => _byDay[day] = spans;

    public void TakeEveryDay(TimeOnly from, TimeOnly to, string? title = null) => _everyDay = [(from, to, title)];

    // The host's «Вечір з» in minutes; null is a studio with no terms (the picker then says 17:00).
    public int? EveningFrom { get; set; }

    public List<Guid> EveningAsked { get; } = [];

    public Task<int?> EveningFromMinutesAsync(TenantId tenant, Guid hallId, CancellationToken cancellationToken)
    {
        EveningAsked.Add(hallId);
        if (Throws)
            throw new InvalidOperationException("schedule.hall_not_found");

        return Task.FromResult(EveningFrom);
    }

    public Task<IReadOnlyList<HallBusySpan>> ForDayAsync(TenantId tenant, Guid hallId, DateOnly date, Guid? excludeSlotId, CancellationToken cancellationToken)
    {
        Asked.Add((hallId, date, excludeSlotId));
        if (Throws)
            throw new InvalidOperationException("schedule.hall_not_found");

        if (_byDay.TryGetValue(date, out var spans))
            return Task.FromResult(spans);

        IReadOnlyList<HallBusySpan> everyDay = [.. _everyDay.Select(s => new HallBusySpan(date.ToDateTime(s.From), date.ToDateTime(s.To), FlowOS.Modules.Scheduling.Application.Queries.HallBusyKind.OwnSchedule, s.Title))];
        return Task.FromResult(everyDay);
    }
}
