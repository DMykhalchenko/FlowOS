// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Commands;

public sealed record SetRentalTermsCommand(
    TenantId LandlordTenantId,
    Guid? HallId,
    long HourPriceKopecks,
    long EveningPriceKopecks,
    TimeOnly EveningFrom,
    int EveningToMinutes,
    bool WeekendAllDayEvening,
    ConfirmationMode Confirmation,
    int FreeCancelHours,
    IReadOnlyCollection<Guid> FreeForActorIds,
    RentalHours Hours,
    bool IsRentable,
    int MinimumMinutes = RentalTerms.StepMinutes,
    bool OwnScheduleWins = true);

public sealed class SetRentalTermsHandler
{
    private readonly IRentalTermsRepository _terms;
    private readonly IPlanQuotaQuery _quota;
    private readonly IStudioHallDirectory _halls;
    private readonly TimeProvider _clock;

    public SetRentalTermsHandler(
        IRentalTermsRepository terms, IPlanQuotaQuery quota, IStudioHallDirectory halls, TimeProvider clock)
    {
        _terms = terms;
        _quota = quota;
        _halls = halls;
        _clock = clock;
    }

    // An upsert on (landlord, hall): the host edits one form, and there is never a second row for it. Two
    // concurrent FIRST saves race on the unique index and the loser gets the DbUpdateException — nothing here
    // retries it, and a host pressing Save twice is the caller's to re-run, which then takes the Update branch.
    // Two concurrent saves of an existing row are last-writer-wins: the form is replaced whole.
    public async Task<RentalTerms> HandleAsync(SetRentalTermsCommand command, CancellationToken cancellationToken)
    {
        // The quota below is a count over a snapshot followed by a write: take the studio's lock first, so two halls turned on at the same
        // moment take turns and the second sees the first.
        await _terms.LockStudioAsync(command.LandlordTenantId, cancellationToken);

        // DEC-381 — the studio's row carries the rules and never makes a hall rentable: whatever the form says, it is saved not for rent.
        if (command.HallId is null)
            command = command with { IsRentable = false };

        var now = _clock.GetUtcNow();
        var existing = await _terms.FindExactAsync(command.LandlordTenantId, command.HallId, cancellationToken);

        // A named hall must be one of the studio's own: terms for a hall that is not its would be rows nobody can read back, and
        // would let a studio claim another's hall id. Then the quota (#7342): turning rentable ON may not take the studio's count of
        // rentable halls past its plan's limit; turning it off, or editing anything else, never is refused.
        var halls = await _halls.ListHallIdsAsync(command.LandlordTenantId, cancellationToken);
        if (command.HallId is { } named && !halls.Contains(named))
            throw new InvalidOperationException("schedule.hall_not_found");

        var limit = await _quota.LimitAsync(command.LandlordTenantId, QuotaKind.RentableHalls, cancellationToken);
        if (limit is not null)
        {
            var before = RentableHallQuota.Snapshot(await _terms.ListForTenantAsync(command.LandlordTenantId, cancellationToken));
            var after = WithChange(before, command, existing, now);
            RentableHallQuota.EnsureChangeFits(limit, halls, before, after);
        }

        // DEC-381 — the rules live on the studio's row. A hall's row carries its two prices and whether it is for rent; its other columns are NOT NULL and are written from the studio's
        // row as it stands now, so they never contradict it — and they are never read (RentalTerms.Compose). With no studio row yet (a studio from before the rules moved) the form is kept whole.
        if (command.HallId is not null && await _terms.FindExactAsync(command.LandlordTenantId, null, cancellationToken) is { } studio)
        {
            command = command with
            {
                EveningFrom = studio.EveningFrom,
                EveningToMinutes = studio.EveningToMinutes,
                WeekendAllDayEvening = studio.WeekendAllDayEvening,
                Confirmation = studio.Confirmation,
                FreeCancelHours = studio.FreeCancelHours,
                FreeForActorIds = [.. studio.FreeForActorIds],
                Hours = studio.Hours,
                MinimumMinutes = studio.MinimumMinutes,
                OwnScheduleWins = studio.OwnScheduleWins,
            };
        }

        if (existing is not null)
        {
            existing.Update(
                command.HourPriceKopecks, command.EveningPriceKopecks, command.EveningFrom, command.EveningToMinutes,
                command.WeekendAllDayEvening, command.Confirmation, command.FreeCancelHours, command.FreeForActorIds, command.Hours, command.IsRentable, now, command.MinimumMinutes, command.OwnScheduleWins);
            await _terms.SaveChangesAsync(cancellationToken);
            return existing;
        }

        var created = RentalTerms.Create(
            command.LandlordTenantId, command.HallId, command.HourPriceKopecks, command.EveningPriceKopecks,
            command.EveningFrom, command.EveningToMinutes, command.WeekendAllDayEvening, command.Confirmation, command.FreeCancelHours,
            command.FreeForActorIds, command.Hours, command.IsRentable, now, command.MinimumMinutes, command.OwnScheduleWins);

        await _terms.AddAsync(created, cancellationToken);
        await _terms.SaveChangesAsync(cancellationToken);
        return created;
    }

    // The studio's rows as they WOULD be after this command, without touching the tracked entity: a row turned on starts its
    // «since» now, one that was already on keeps it, one turned off drops out.
    private static IReadOnlyList<RentableHallQuota.Row> WithChange(
        IReadOnlyList<RentableHallQuota.Row> before, SetRentalTermsCommand command, RentalTerms? existing, DateTimeOffset now)
    {
        var current = before.FirstOrDefault(r => r.HallId == command.HallId);
        var since = command.IsRentable
            ? (existing?.IsRentable == true ? current.Since : now)
            : now;

        return [.. before.Where(r => r.HallId != command.HallId), new RentableHallQuota.Row(command.HallId, command.IsRentable, since)];
    }
}
