// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;

namespace FlowOS.Modules.CRM.Application.PlatformAdmin;

public sealed record GetStudioStudentCountForOperatorQuery(OperatorContext Operator, Guid StudioId);

/// <summary>A number and nothing else: the type has no member that could carry a person (D34-S2, INV-PRIV-003).</summary>
public sealed record StudioStudentCount(int Students);

/// <summary>
/// The number of students a space has, for the operator's studio card (#7554, D34-S2). A student here is a CRM client of the space
/// with status <c>Active</c> who is not erased — blocked, inactive and erased people are not counted. Writes no audit entry of its own:
/// it is composed into the studio detail, whose opening the Platform module has already recorded (see
/// <c>GetStudioPaymentConnectionsForOperatorHandler</c>); the mandatory <see cref="OperatorContext"/> keeps the read attributable.
/// </summary>
public sealed class GetStudioStudentCountForOperatorHandler
{
    private readonly IClientRepository _clients;

    public GetStudioStudentCountForOperatorHandler(IClientRepository clients) => _clients = clients;

    public async Task<StudioStudentCount> HandleAsync(GetStudioStudentCountForOperatorQuery query, CancellationToken cancellationToken)
        => new(await _clients.CountActiveAsync(new TenantId(query.StudioId), cancellationToken).ConfigureAwait(false));
}
