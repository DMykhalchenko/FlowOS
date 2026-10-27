// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Queries;

// The terms of one hall a teacher MAY ask for, as the studio publishes them for rent — and nothing else. FreeForSearcher answers only for the
// asker («безкоштовно» by agreement); the list of everyone a studio lets use the hall free never leaves Leasing.
public sealed record OfferedHall(
    Guid HallId,
    long HourPriceKopecks,
    long EveningPriceKopecks,
    TimeOnly EveningFrom,
    ConfirmationMode Confirmation,
    RentalHours Hours,
    bool FreeForSearcher,
    // #8485 — the free-cancellation window the studio states, in hours; the public «Зали в оренду» sheet draws it.
    int FreeCancelHours = 0);

public sealed record ListOfferedHallsQuery(TenantId LandlordTenantId, PlatformActorId Searcher);

// «Find a hall» (#7361, D16-R4) reads across studios, so what it is allowed to see is decided here, once: a hall is offered when the terms that
// apply to it say IsRentable (its own row, else the studio's default) AND it is within the plan's rentable-halls limit — the same arithmetic
// a rental request is held to, so the list never offers a hall that would be refused when asked for.
public sealed class ListOfferedHallsHandler
{
    private readonly IRentalTermsRepository _terms;
    private readonly IStudioHallDirectory _directory;
    private readonly IPlanQuotaQuery _quota;

    public ListOfferedHallsHandler(IRentalTermsRepository terms, IStudioHallDirectory directory, IPlanQuotaQuery quota)
    {
        _terms = terms;
        _directory = directory;
        _quota = quota;
    }

    public async Task<IReadOnlyList<OfferedHall>> HandleAsync(ListOfferedHallsQuery query, CancellationToken cancellationToken)
    {
        var rows = await _terms.ListForTenantAsync(query.LandlordTenantId, cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0)
            return [];

        var halls = await _directory.ListHallIdsAsync(query.LandlordTenantId, cancellationToken).ConfigureAwait(false);
        var offered = RentableHallQuota.RentableHalls(halls, RentableHallQuota.Snapshot(rows));

        var limit = await _quota.LimitAsync(query.LandlordTenantId, QuotaKind.RentableHalls, cancellationToken).ConfigureAwait(false);
        if (limit is { } max)
            offered = [.. offered.Take(max)];

        var byHall = rows.Where(r => r.HallId is not null).ToDictionary(r => r.HallId!.Value);
        var fallback = rows.FirstOrDefault(r => r.HallId is null);

        return
        [
            .. offered
                .Select(h => (Hall: h, Terms: byHall.TryGetValue(h, out var own) ? (fallback is not null ? RentalTerms.Compose(fallback, own) : own) : fallback))
                .Where(x => x.Terms is not null)
                .Select(x => new OfferedHall(
                    x.Hall, x.Terms!.HourPriceKopecks, x.Terms.EveningPriceKopecks, x.Terms.EveningFrom,
                    x.Terms.Confirmation, x.Terms.Hours, x.Terms.IsFreeFor(query.Searcher.Value), x.Terms.FreeCancelHours)),
        ];
    }
}
