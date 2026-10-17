// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Application.Queries;

// The landlord's list. The landlord is the TENANT the caller supplies, and the Web layer must take it from the signed-in session, never from a
// request field: that is the whole of the rule «a teacher (the payer) cannot call it for a landlord's tenant» — the rows are tenant-owned
// by the studio and the payer has no door to them from here. The payer's own list is `ListForPayerAsync`, a different read.
public sealed class ListRentChargesForLandlordHandler
{
    private readonly IRentChargeRepository _charges;

    public ListRentChargesForLandlordHandler(IRentChargeRepository charges) => _charges = charges;

    public async Task<RentChargeListPage> HandleAsync(ListRentChargesForLandlordQuery query, CancellationToken cancellationToken)
    {
        if ((query.Year is null) != (query.Month is null))
            throw new InvalidOperationException("rent_charge.month_incomplete");

        if (query.Month is < 1 or > 12 || query.Year is < 2000 or > 2200)
            throw new InvalidOperationException("rent_charge.month_invalid");

        if (query.Skip < 0 || query.Take is < 1 or > ListRentChargesForLandlordQuery.MaxPageSize)
            throw new InvalidOperationException("rent_charge.page_invalid");

        DateTimeOffset? from = null;
        DateTimeOffset? to = null;
        if (query is { Year: { } year, Month: { } month })
        {
            // The month in the STUDIO's zone: its first instant to the first instant of the next month, both turned into UTC.
            var zone = query.StudioTimeZoneId is null ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(query.StudioTimeZoneId);
            from = StartOfMonthUtc(year, month, zone);
            to = month == 12 ? StartOfMonthUtc(year + 1, 1, zone) : StartOfMonthUtc(year, month + 1, zone);
        }

        return await _charges
            .QueryForLandlordAsync(query.LandlordTenantId, query.Status, from, to, query.Skip, query.Take, cancellationToken)
            .ConfigureAwait(false);
    }

    private static DateTimeOffset StartOfMonthUtc(int year, int month, TimeZoneInfo zone)
    {
        var wall = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(wall, zone.GetUtcOffset(wall)).ToUniversalTime();
    }
}
