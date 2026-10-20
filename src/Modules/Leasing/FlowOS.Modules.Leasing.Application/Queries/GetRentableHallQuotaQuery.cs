// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;

namespace FlowOS.Modules.Leasing.Application.Queries;

// «Залів для оренди · 1 з 1 · Pro — без ліміту»: the limit and the count, in one read. `Limit` is null for Pro (no limit). `Used` is the studio's rentable halls
// counted by the SAME arithmetic the guard on SetRentalTerms uses, so the row and the refusal agree on a quiet studio. It is three reads without the studio lock the guard takes: a save landing between them can show a count that matches neither state, for one render.
public sealed record RentableHallQuotaDto(int? Limit, int Used)
{
    public bool IsOver => Limit is { } max && Used > max;
}

public sealed record GetRentableHallQuotaQuery(TenantId LandlordTenantId);

public sealed class GetRentableHallQuotaHandler
{
    private readonly IRentalTermsRepository _terms;
    private readonly IStudioHallDirectory _halls;
    private readonly IPlanQuotaQuery _quota;

    public GetRentableHallQuotaHandler(IRentalTermsRepository terms, IStudioHallDirectory halls, IPlanQuotaQuery quota)
    {
        _terms = terms;
        _halls = halls;
        _quota = quota;
    }

    public async Task<RentableHallQuotaDto> HandleAsync(GetRentableHallQuotaQuery query, CancellationToken cancellationToken)
    {
        var halls = await _halls.ListHallIdsAsync(query.LandlordTenantId, cancellationToken).ConfigureAwait(false);
        var rows = await _terms.ListForTenantAsync(query.LandlordTenantId, cancellationToken).ConfigureAwait(false);
        var limit = await _quota.LimitAsync(query.LandlordTenantId, QuotaKind.RentableHalls, cancellationToken).ConfigureAwait(false);

        return new RentableHallQuotaDto(limit, RentableHallQuota.RentableHalls(halls, RentableHallQuota.Snapshot(rows)).Count);
    }
}
