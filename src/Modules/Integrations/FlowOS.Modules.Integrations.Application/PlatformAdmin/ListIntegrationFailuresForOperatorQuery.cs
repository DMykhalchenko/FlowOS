// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.PlatformAdmin;

/// <summary>
/// Currently-recorded integration failures, grouped by studio/provider/error code, for #5989's operator
/// view. Deliberately no operator context or read-audit entry: every row is a count, never a subject or a
/// token (ADR-0022 §2 — same standing as <c>ListFailedNotificationsForOperatorQuery</c>).
/// </summary>
public sealed record ListIntegrationFailuresForOperatorQuery(DateTimeOffset FromUtc, DateTimeOffset ToUtc);

public sealed class ListIntegrationFailuresForOperatorHandler
{
    private readonly IPlatformAdminIntegrationRepository _integrations;

    public ListIntegrationFailuresForOperatorHandler(IPlatformAdminIntegrationRepository integrations)
        => _integrations = integrations;

    public Task<IReadOnlyList<IntegrationFailureGroup>> HandleAsync(
        ListIntegrationFailuresForOperatorQuery query, CancellationToken cancellationToken)
        => _integrations.ListFailureGroupsAsync(query.FromUtc, query.ToUtc, cancellationToken);
}
