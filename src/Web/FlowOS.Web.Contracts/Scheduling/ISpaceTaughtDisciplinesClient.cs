// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

// #8317 — «Із ваших занять» of the space's disciplines (board SpaceDisc): what the studio's own classes already carry.
public interface ISpaceTaughtDisciplinesClient
{
    Task<IReadOnlyList<string>> GetAsync(TenantId tenantId, CancellationToken cancellationToken);
}
