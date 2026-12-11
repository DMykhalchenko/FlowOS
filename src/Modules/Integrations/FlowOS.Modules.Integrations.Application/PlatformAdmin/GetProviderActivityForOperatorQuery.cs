// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Application.PlatformAdmin;

/// <summary>DEC-321 (D37-I1, #7585) — a provider's row of the operator's table of providers. A date and a count only, so no read-audit entry (ADR-0022 §2).</summary>
public sealed record GetProviderActivityForOperatorQuery(OperatorContext Operator, ExternalProvider Provider, DateTimeOffset FailuresSinceUtc);

public sealed class GetProviderActivityForOperatorHandler
{
    private readonly IPlatformAdminIntegrationRepository _integrations;

    public GetProviderActivityForOperatorHandler(IPlatformAdminIntegrationRepository integrations) => _integrations = integrations;

    public Task<ProviderActivity> HandleAsync(GetProviderActivityForOperatorQuery query, CancellationToken cancellationToken)
        => _integrations.GetProviderActivityAsync(query.Provider, query.FailuresSinceUtc, cancellationToken);
}
