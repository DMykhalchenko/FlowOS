// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Queries;

// DEC-376 — «Створити» of the premises wizard's hall mode asks this BEFORE the hall exists. The hall (Scheduling) and its terms (Leasing) are two modules with two
// stores, so nothing can undo the first if the second is refused; the refusal has to come first. It writes nothing: the terms are built through the domain's own
// factory for a hall that is not there yet (every bound, typed refusal and all), and the plan's rentable-halls limit is compared to the studio's count plus the new hall.
public sealed record CheckNewHallRentalTermsQuery(TenantId LandlordTenantId, RentalTermsForm Form);

public sealed class CheckNewHallRentalTermsHandler
{
    private readonly IRentalTermsRepository _terms;
    private readonly IPlanQuotaQuery _quota;
    private readonly IStudioHallDirectory _halls;
    private readonly TimeProvider _clock;

    public CheckNewHallRentalTermsHandler(IRentalTermsRepository terms, IPlanQuotaQuery quota, IStudioHallDirectory halls, TimeProvider clock)
    {
        _terms = terms;
        _quota = quota;
        _halls = halls;
        _clock = clock;
    }

    // Throws the domain's typed InvalidOperationException (rental_terms.* or platform.quota_exceeded.rentable_halls) and returns when the terms would be accepted now.
    // «Accepted now» is all it can promise: another hall may take the quota before the terms are saved, and that is the one outcome the caller answers with a hall
    // without rent, not a rollback.
    public async Task HandleAsync(CheckNewHallRentalTermsQuery query, CancellationToken cancellationToken)
    {
        var command = query.Form.ToCommand(query.LandlordTenantId);

        // Throwaway: never added to the repository.
        var newHall = Guid.NewGuid();
        var now = _clock.GetUtcNow();
        _ = RentalTerms.Create(
            command.LandlordTenantId, newHall, command.HourPriceKopecks, command.EveningPriceKopecks, command.EveningFrom, command.EveningToMinutes,
            command.WeekendAllDayEvening, command.Confirmation, command.FreeCancelHours, command.FreeForActorIds, command.Hours, command.IsRentable, now, command.MinimumMinutes, command.OwnScheduleWins);

        if (!command.IsRentable)
            return;

        var limit = await _quota.LimitAsync(query.LandlordTenantId, QuotaKind.RentableHalls, cancellationToken).ConfigureAwait(false);
        if (limit is null)
            return;

        // The same rule SetRentalTerms applies once the hall exists, asked now: the studio's halls plus this one, and its rows plus this hall's own row.
        var halls = await _halls.ListHallIdsAsync(query.LandlordTenantId, cancellationToken).ConfigureAwait(false);
        var before = RentableHallQuota.Snapshot(await _terms.ListForTenantAsync(query.LandlordTenantId, cancellationToken).ConfigureAwait(false));
        var after = new List<RentableHallQuota.Row>(before) { new(newHall, true, now) };

        RentableHallQuota.EnsureChangeFits(limit, [.. halls, newHall], before, after);
    }
}
