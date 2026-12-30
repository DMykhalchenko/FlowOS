// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

/// <summary>#13165 — composes Leasing (charges, rentals), Scheduling (classes, halls) and Attendance (a count per closed class). One DI scope per call (ADR-0014).</summary>
public sealed class RentMonthClient : IRentMonthClient
{
    private readonly IServiceScopeFactory _scopes;

    public RentMonthClient(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<RentMonthDto> GetAsync(TenantId landlordTenantId, int? year, int? month, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var time = services.GetRequiredService<StudioTime>();
        var today = time.Today;
        var first = new DateTime(year ?? today.Year, month ?? today.Month, 1);
        var from = time.StartOfDay(first);
        var to = time.StartOfDay(first.AddMonths(1));
        var now = time.UtcNow;

        var charges = await services.GetRequiredService<IRentChargeRepository>().ListForLandlordAsync(landlordTenantId, cancellationToken).ConfigureAwait(false);
        var requests = await services.GetRequiredService<IHallRentalRequestRepository>().ListForLandlordAsync(landlordTenantId, cancellationToken).ConfigureAwait(false);
        // The repository's upper bound is inclusive; a class at midnight of the 1st belongs to the next month.
        var slots = (await services.GetRequiredService<IScheduleSlotRepository>().GetInWindowAsync(landlordTenantId, from, to, cancellationToken).ConfigureAwait(false))
            .Where(s => s.TimeRange is { } range && range.StartUtc < to)
            .ToList();
        var held = RentMonthCalculator.HeldClasses(slots, now);
        var present = held.Count == 0
            ? new Dictionary<Guid, int>()
            : await services.GetRequiredService<IActOccurrenceRepository>()
                .CountPresentStudentsBySlotsAsync(landlordTenantId, [.. held.Select(h => h.SlotId)], cancellationToken).ConfigureAwait(false);
        var halls = (await services.GetRequiredService<IHallRepository>().GetByTenantAsync(landlordTenantId, cancellationToken).ConfigureAwait(false))
            .ToDictionary(h => h.Id.Value, h => h.Name);
        var space = await services.GetRequiredService<ITenantRepository>().FindAsync(landlordTenantId, cancellationToken).ConfigureAwait(false);

        return new RentMonthDto(
            space?.Name ?? string.Empty,
            first.Year,
            first.Month,
            first.Year == today.Year && first.Month == today.Month,
            RentMonthCalculator.Build(charges, requests, slots, held, present, halls, from, to, now));
    }
}
