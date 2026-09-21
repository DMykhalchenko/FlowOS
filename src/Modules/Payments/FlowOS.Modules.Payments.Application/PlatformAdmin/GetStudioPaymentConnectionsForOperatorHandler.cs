// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Payments.Application.PlatformAdmin;

public sealed record GetStudioPaymentConnectionsForOperatorQuery(OperatorContext Operator, Guid StudioId);

/// <summary>
/// The payment connections of one studio, for the operator's studio detail (#6026).
/// </summary>
/// <remarks>
/// Writes no audit entry of its own, deliberately: it is composed into the studio detail, whose opening the
/// Platform module has already recorded once (<c>platform.studios.open</c>, spec → Audit: «once per opening,
/// not once per section»), and Payments cannot reference Platform's trail. The mandatory
/// <see cref="OperatorContext"/> is what keeps the read attributable and the caller an operator surface.
/// There is no recorded connection failure anywhere in this module, so none is reported: a health state
/// this query cannot know is not invented for it.
/// </remarks>
public sealed class GetStudioPaymentConnectionsForOperatorHandler
{
    private readonly IPlatformAdminPaymentConnectionRepository _connections;

    public GetStudioPaymentConnectionsForOperatorHandler(IPlatformAdminPaymentConnectionRepository connections)
        => _connections = connections;

    public Task<IReadOnlyList<StudioPaymentConnection>> HandleAsync(
        GetStudioPaymentConnectionsForOperatorQuery query, CancellationToken cancellationToken)
        => _connections.ListForStudioAsync(query.StudioId, cancellationToken);
}
