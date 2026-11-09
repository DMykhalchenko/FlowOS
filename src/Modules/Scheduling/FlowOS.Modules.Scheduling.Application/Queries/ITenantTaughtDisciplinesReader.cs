// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #8317 — «Із ваших занять» on the space's disciplines (board SpaceDisc): the disciplines the studio's own classes already carry — a draft is not taught yet and a cancelled
// class is not taught any more. The studio's tenant is the only filter, so another studio's classes never reach the answer.
public interface ITenantTaughtDisciplinesReader
{
    Task<IReadOnlyList<string>> GetAsync(TenantId tenantId, CancellationToken cancellationToken);
}
