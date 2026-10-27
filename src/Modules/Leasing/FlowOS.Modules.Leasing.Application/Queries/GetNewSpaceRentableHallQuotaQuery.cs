// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;

namespace FlowOS.Modules.Leasing.Application.Queries;

// #8649 — the quota row of the «Новий простір» path. The studio does not exist yet, so there is nothing to count and
// nobody's plan to read: it starts on the free plan with no halls. The limit comes from the plan's own configuration,
// never from a number written in the UI.
public sealed class GetNewSpaceRentableHallQuotaHandler
{
    private readonly IPlanQuotaQuery _quota;

    public GetNewSpaceRentableHallQuotaHandler(IPlanQuotaQuery quota) => _quota = quota;

    public Task<RentableHallQuotaDto> HandleAsync(CancellationToken cancellationToken)
        => Task.FromResult(new RentableHallQuotaDto(_quota.NewStudioLimit(QuotaKind.RentableHalls), 0));
}
