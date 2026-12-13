// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

// A singleton that opens a fresh DI scope per operation (ADR-0014, WebClientScopeIsolationGuardTests): a circuit shares one DbContext, and a picker that asks for a day while its parent loads would
// race it.
public sealed class HallBusyClient : IHallBusyClient
{
    private readonly IServiceScopeFactory _scopes;

    public HallBusyClient(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<IReadOnlyDictionary<DateOnly, IReadOnlyList<HallBusySpan>>> ForMonthAsync(TenantId tenant, Guid hallId, DateOnly month, Guid? excludeSlotId, CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var services = scope.ServiceProvider;

        var studio = await services.GetRequiredService<ITenantRepository>().FindAsync(tenant, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.hall_not_found");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(studio.TimeZoneId);

        var days = await services.GetRequiredService<GetHallBusyIntervalsHandler>()
            .HandleAsync(new GetHallBusyIntervalsQuery(
                tenant, new HallId(hallId), new DateOnly(month.Year, month.Month, 1), DateTime.DaysInMonth(month.Year, month.Month), studio.TimeZoneId, excludeSlotId), cancellationToken)
            .ConfigureAwait(false);

        return days.ToDictionary(
            day => day.Date,
            day => (IReadOnlyList<HallBusySpan>)
            [
                .. day.Intervals.Select(i => new HallBusySpan(
                    TimeZoneInfo.ConvertTime(i.StartUtc, zone).DateTime, TimeZoneInfo.ConvertTime(i.EndUtc, zone).DateTime, i.Kind, i.Title)),
            ]);
    }

    public async Task<int?> EveningFromMinutesAsync(TenantId tenant, Guid hallId, CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();

        // The hall's own terms, else the studio's (ResolveAsync answers with whichever applies); a studio that never set them has none, and the picker says 17:00.
        var terms = await scope.ServiceProvider.GetRequiredService<IRentalTermsRepository>()
            .ResolveAsync(tenant, hallId, cancellationToken).ConfigureAwait(false);
        return terms is null ? null : terms.EveningFrom.Hour * 60 + terms.EveningFrom.Minute;
    }
}
