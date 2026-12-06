// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Application.Subscriptions;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>
/// The table «За містами» (DEC-316, #7581): active spaces, bookings of the week and spaces with Pro, by city, folded by
/// <see cref="MetricsByCity"/>. <paramref name="BookingsByTenant"/> comes from the caller because the booking event is another
/// module's, and Platform may not name it. Counts only, like <see cref="GetStudioStatusCountsQuery"/>: the rows carry no studio,
/// so no operator context or read-audit entry is owed.
/// </summary>
public sealed record GetMetricsByCityQuery(IReadOnlyDictionary<Guid, long> BookingsByTenant);

public sealed class GetMetricsByCityQueryHandler
{
    private readonly IPlatformAdminStudioRepository _studios;
    private readonly ISubscriptionRepository _subscriptions;
    private readonly ICityReference _cities;
    private readonly TimeProvider _clock;

    public GetMetricsByCityQueryHandler(
        IPlatformAdminStudioRepository studios, ISubscriptionRepository subscriptions, ICityReference cities, TimeProvider clock)
    {
        _studios = studios;
        _subscriptions = subscriptions;
        _cities = cities;
        _clock = clock;
    }

    public async Task<IReadOnlyList<CityMetricsRow>> HandleAsync(GetMetricsByCityQuery query, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var proIds = (await _subscriptions.ListForStudiosAsync(cancellationToken).ConfigureAwait(false))
            .Where(s => s.GrantsPro(now))
            .Select(s => s.Subject.Id)
            .ToHashSet();

        var studios = await _studios.ListActiveLocalitiesAsync(cancellationToken).ConfigureAwait(false);

        return MetricsByCity.Fold(
            studios.Select(s => new SpaceMetricsInput(
                s.Locality,
                (int)Math.Min(query.BookingsByTenant.GetValueOrDefault(s.Id), int.MaxValue),
                proIds.Contains(s.Id))),
            _cities);
    }
}
