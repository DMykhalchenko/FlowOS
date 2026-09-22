// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Integrations.Application.PlatformAdmin;

public sealed record ListStudioIntegrationsForOperatorQuery(OperatorContext Operator, Guid StudioId);

/// <summary>
/// The integrations of one studio, for the operator's studio detail (#6027).
/// </summary>
/// <remarks>
/// Writes no audit entry of its own, deliberately: it is composed into the studio detail, whose opening the
/// Platform module has already recorded once (<c>platform.studios.open</c>, spec → Audit: «once per opening,
/// not once per section»), and Integrations cannot reference Platform's trail. The mandatory
/// <see cref="OperatorContext"/> is what keeps the read attributable and the caller an operator surface.
/// </remarks>
public sealed class ListStudioIntegrationsForOperatorHandler
{
    private readonly IPlatformAdminIntegrationRepository _integrations;

    public ListStudioIntegrationsForOperatorHandler(IPlatformAdminIntegrationRepository integrations)
        => _integrations = integrations;

    public Task<IReadOnlyList<StudioIntegration>> HandleAsync(
        ListStudioIntegrationsForOperatorQuery query, CancellationToken cancellationToken)
        => _integrations.ListForStudioAsync(query.StudioId, cancellationToken);
}
