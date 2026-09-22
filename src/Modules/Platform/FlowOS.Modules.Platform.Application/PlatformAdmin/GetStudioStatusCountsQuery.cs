// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>
/// Every studio's status right now, for #5990's metrics page. Deliberately no operator context or
/// read-audit entry: this exposes counts only, never a subject, so it carries the same standing as the
/// header line <see cref="ListStudiosForOperatorHandler"/> already returns unaudited.
/// </summary>
public sealed record GetStudioStatusCountsQuery;

public sealed class GetStudioStatusCountsQueryHandler
{
    private readonly IPlatformAdminStudioRepository _studios;

    public GetStudioStatusCountsQueryHandler(IPlatformAdminStudioRepository studios) => _studios = studios;

    public Task<IReadOnlyDictionary<TenantStatus, int>> HandleAsync(
        GetStudioStatusCountsQuery query, CancellationToken cancellationToken)
        => _studios.CountByStatusAsync(cancellationToken);
}
