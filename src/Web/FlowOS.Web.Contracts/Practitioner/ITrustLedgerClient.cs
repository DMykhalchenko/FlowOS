// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Web.Practitioner;

public interface ITrustLedgerClient
{
    Task<TrustLedgerSummaryDto?> GetOwnLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<TrustLedgerSummaryDto> OpenLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TrustLedgerEntryDto>> GetOwnEntriesAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RoleTrustBreakdown>> GetTrustByRoleAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
