// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Leasing;

/// <summary>
/// D16-R6 / DEC-380 — answers Scheduling's <see cref="IHallRentalClosure"/> from Leasing: the hall's terms (its own row, or the studio's default) say the own
/// schedule does NOT win, and a CONFIRMED rental overlaps the window. In the Web layer because it needs both modules and neither may reference the other — the
/// mirror of <see cref="HallWindowAvailability"/>.
/// </summary>
/// <remarks>
/// A hall with no terms, or with the setting on (the default), is never closed. A Pending request closes nothing: only a confirmed one has given the window away.
/// <para>
/// Scheduling's OWN projection of the live grants is read first (DEC-098: a write is not blocked on another module): a window that no grant of the hall meets cannot be rented, so
/// Leasing is not asked at all — which is every ordinary class of every studio. Leasing is read only when a grant meets the window, and only then for the setting and the requests.
/// </para>
/// </remarks>
public sealed class HallRentalClosure : IHallRentalClosure
{
    private readonly IRentalTermsRepository _terms;
    private readonly IHallRentalRequestRepository _requests;
    private readonly ILeasedHostGrantRepository _grants;

    public HallRentalClosure(IRentalTermsRepository terms, IHallRentalRequestRepository requests, ILeasedHostGrantRepository grants)
    {
        _terms = terms;
        _requests = requests;
        _grants = grants;
    }

    public async Task<bool> IsClosedByRentalAsync(
        TenantId studioTenantId, HallId hallId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken)
    {
        var grants = await _grants.ListForHallAsync(studioTenantId, hallId, startUtc, endUtc, cancellationToken).ConfigureAwait(false);
        if (grants.Count == 0)
            return false;

        var terms = await _terms.ResolveAsync(studioTenantId, hallId.Value, cancellationToken).ConfigureAwait(false);
        if (terms is not { OwnScheduleWins: false })
            return false;

        var confirmed = await _requests
            .ListConfirmedOverlappingAsync(studioTenantId, hallId.Value, startUtc, endUtc, excludeId: null, cancellationToken)
            .ConfigureAwait(false);

        return confirmed.Count > 0;
    }
}
