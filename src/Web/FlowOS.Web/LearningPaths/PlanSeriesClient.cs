// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.LearningPaths;

/// <summary>One recurring series a plan step can be bound to: its title and when it runs («вт, чт 19:00»), in the studio's time.</summary>
public sealed record PlanSeriesOption(Guid SeriesId, string Title, string When, IReadOnlyList<string> Disciplines);

// «Серія» of the step sheet (board LearningPlanStepSeries, D52-J4): the plan owner's own series of the step's discipline, read from the classes
// they hold over the next weeks. A studio plan reads the studio's classes; a teacher's plan reads the classes the teacher OWNS, wherever they
// are held — a class in a rented hall carries the hall's tenant, so this never filters by tenant for a teacher. A series the teacher only leads
// for a studio is the studio's, not theirs.
public interface IPlanSeriesClient
{
    Task<IReadOnlyList<PlanSeriesOption>> GetAsync(PlanOwner owner, string? discipline, CancellationToken cancellationToken);
}

// ADR-0014: a fresh DI child scope per call, so two calls on one circuit never share its DbContext.
internal sealed class PlanSeriesClient(IServiceScopeFactory scopeFactory, TimeProvider clock, StudioTime studioTime) : IPlanSeriesClient
{
    // A series is found by the classes it still has ahead; a weekly series shows every weekday it runs within this window.
    internal const int WindowDays = 56;

    public async Task<IReadOnlyList<PlanSeriesOption>> GetAsync(PlanOwner owner, string? discipline, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var slots = scope.ServiceProvider.GetRequiredService<IScheduleSlotRepository>();
        var now = clock.GetUtcNow();
        var to = now.AddDays(WindowDays);

        IReadOnlyList<ScheduleSlot> held = owner.Kind == PlanOwnerKind.Studio
            ? await slots.GetActiveByTenantAndDateRangeAsync(owner.TenantId!.Value, now, to, cancellationToken).ConfigureAwait(false)
            : await slots.GetOwnedOrLedInWindowAsync(new PlatformActorId(owner.Id), [], now, to, cancellationToken).ConfigureAwait(false);

        var mine = owner.Kind == PlanOwnerKind.Studio
            ? SlotOwner.Studio(owner.TenantId!.Value)
            : SlotOwner.Practitioner(new PlatformActorId(owner.Id));

        var culture = CultureInfo.CurrentUICulture;
        return [.. held
            .Where(s => s.RecurrenceGroupId is not null && s.Owner == mine && s.Status != ScheduleSlotStatus.Cancelled && s.TimeRange is not null)
            .Where(s => discipline is null || s.EffectiveParts.Any(p => string.Equals(p.Discipline, discipline, StringComparison.OrdinalIgnoreCase)))
            .GroupBy(s => s.RecurrenceGroupId!.Value)
            .Select(g =>
            {
                var starts = g.Select(s => studioTime.ToDisplay(s.TimeRange!.Value.StartUtc)).OrderBy(t => t).ToList();
                var disciplines = g.SelectMany(s => s.EffectiveParts.Select(p => p.Discipline)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                return new PlanSeriesOption(g.Key, g.OrderBy(s => s.TimeRange!.Value.StartUtc).First().Title, When(starts, culture), disciplines);
            })
            .OrderBy(o => o.Title, StringComparer.CurrentCulture)
            .ThenBy(o => o.When, StringComparer.Ordinal)];
    }

    // «вт, чт 19:00»: the weekdays from Monday, then the time of the nearest class.
    internal static string When(IReadOnlyList<DateTimeOffset> starts, CultureInfo culture)
    {
        var days = starts.Select(t => t.DayOfWeek).Distinct().OrderBy(d => ((int)d + 6) % 7)
            .Select(d => culture.DateTimeFormat.GetAbbreviatedDayName(d).TrimEnd('.').ToLower(culture));
        return $"{string.Join(", ", days)} {starts[0].ToString("HH:mm", CultureInfo.InvariantCulture)}";
    }
}
