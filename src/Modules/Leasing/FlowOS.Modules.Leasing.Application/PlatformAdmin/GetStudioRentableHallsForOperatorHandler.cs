// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;

namespace FlowOS.Modules.Leasing.Application.PlatformAdmin;

public sealed record GetStudioRentableHallsForOperatorQuery(OperatorContext Operator, Guid StudioId);

/// <summary>
/// «зали в оренду N з M» of the operator's studio card (#7555, D34-S2: «ліміти»): the plan's limit (null for a space with Pro) and the halls the space rents
/// out, counted by the very arithmetic the guard on the rental terms uses (<see cref="GetRentableHallQuotaHandler"/>), so the card and the refusal a host meets
/// agree. Two numbers, never a hall. Writes no audit entry of its own — it is composed into the studio detail, whose opening the Platform module has already recorded.
/// </summary>
public sealed class GetStudioRentableHallsForOperatorHandler
{
    private readonly GetRentableHallQuotaHandler _quota;

    public GetStudioRentableHallsForOperatorHandler(GetRentableHallQuotaHandler quota) => _quota = quota;

    public Task<RentableHallQuotaDto> HandleAsync(GetStudioRentableHallsForOperatorQuery query, CancellationToken cancellationToken)
        => _quota.HandleAsync(new GetRentableHallQuotaQuery(new TenantId(query.StudioId)), cancellationToken);
}
