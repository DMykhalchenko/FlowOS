// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Commands;

// The rentable-halls quota (#7342, DEC-221 item 3). Platform states the LIMIT (IPlanQuotaQuery) and counts nothing; Leasing owns
// what is counted — the studio's halls that are for rent — and compares. A hall is for rent when the terms that apply to it say so:
// its own row if it has one, otherwise the studio's default row. Pure over snapshots, so a change can be asked about BEFORE it is
// made (the guard on SetRentalTerms) and the same arithmetic answers «is this hall within the quota» when a request comes in.
internal static class RentableHallQuota
{
    internal readonly record struct Row(Guid? HallId, bool IsRentable, DateTimeOffset Since);

    public static Row[] Snapshot(IEnumerable<RentalTerms> rows) =>
        [.. rows.Select(r => new Row(r.HallId, r.IsRentable, r.RentableSince ?? r.UpdatedAt))];

    // The rentable halls, the first-offered first. A hall with its own row follows it; one without follows the default row.
    // A hall created under a rentable default row is rentable at once and never passes SetRentalTerms, so the settings screen can show it as
    // rentable while the first-`limit` rule gives it no requests: the guard on requests and confirmations is what holds the limit.
    public static List<Guid> RentableHalls(IReadOnlyList<Guid> halls, IReadOnlyList<Row> rows)
    {
        var byHall = rows.Where(r => r.HallId is not null).ToDictionary(r => r.HallId!.Value);
        var fallback = rows.Where(r => r.HallId is null).Cast<Row?>().FirstOrDefault();

        // Ties — halls under one shared default row have the same «since» — keep the order the DIRECTORY gave the halls in: the studio's own
        // order, stable from one call to the next, instead of the arbitrary order of random ids. Hall has no creation time yet, so «the hall that
        // has been in use longest» cannot be said; that is a Scheduling change tracked on its own.
        return halls
            .Select((h, index) => (Hall: h, Index: index, Row: byHall.TryGetValue(h, out var own) ? own : fallback))
            .Where(x => x.Row is { IsRentable: true })
            .OrderBy(x => x.Row!.Value.Since)
            .ThenBy(x => x.Index)
            .Select(x => x.Hall)
            .ToList();
    }

    // Refuses a change that would ADD rentable halls past the limit. An edit that adds none is never refused — a studio that fell
    // over its quota when a subscription lapsed can still change a price — and `null` is Pro's «no limit».
    public static void EnsureChangeFits(
        int? limit, IReadOnlyList<Guid> halls, IReadOnlyList<Row> before, IReadOnlyList<Row> after)
    {
        if (limit is not { } max)
            return;

        var countBefore = RentableHalls(halls, before).Count;
        var countAfter = RentableHalls(halls, after).Count;

        if (countAfter > countBefore && countAfter > max)
            throw new InvalidOperationException(DomainErrorCodes.Platform.QuotaExceededRentableHalls);
    }

    // «A lowered quota stops new use and keeps confirmed requests»: a hall beyond the first `limit` rentable ones takes no new
    // request and no new confirmation, and what was already confirmed is left alone.
    public static async Task EnsureHallIsWithinQuotaAsync(
        TenantId landlordTenantId,
        Guid hallId,
        IRentalTermsRepository terms,
        IStudioHallDirectory directory,
        IPlanQuotaQuery quota,
        CancellationToken cancellationToken)
    {
        var limit = await quota.LimitAsync(landlordTenantId, QuotaKind.RentableHalls, cancellationToken).ConfigureAwait(false);
        if (limit is not { } max)
            return;

        var halls = await directory.ListHallIdsAsync(landlordTenantId, cancellationToken).ConfigureAwait(false);
        var rows = Snapshot(await terms.ListForTenantAsync(landlordTenantId, cancellationToken).ConfigureAwait(false));

        if (!RentableHalls(halls, rows).Take(max).Contains(hallId))
            throw new InvalidOperationException(DomainErrorCodes.Platform.QuotaExceededRentableHalls);
    }
}
