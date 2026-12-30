// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Web.Leasing;

// #13165 (D52-P13, boards RentMonth, DeskRentMonth) — what a space's halls brought in one month: hours, sums, classes held and a total of people, never a name.
public interface IRentMonthClient
{
    // Null year and month = the month that runs now in the space's time zone.
    Task<RentMonthDto> GetAsync(TenantId landlordTenantId, int? year, int? month, CancellationToken cancellationToken);
}

// IsCurrent: the month that runs now, after which there is nothing to step to.
public sealed record RentMonthDto(string SpaceName, int Year, int Month, bool IsCurrent, IReadOnlyList<RentMonthHall> Halls)
{
    public long ReceivedKopecks => Halls.Sum(h => h.ReceivedKopecks);
    public long DueKopecks => Halls.Sum(h => h.DueKopecks);
    public long SumKopecks => ReceivedKopecks + DueKopecks;
    public TimeSpan Rented => Halls.Aggregate(TimeSpan.Zero, (sum, hall) => sum + hall.Rented);
}
