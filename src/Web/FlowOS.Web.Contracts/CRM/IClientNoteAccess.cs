// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.CRM;

// Who may read and write the note about a student (DEC-271, D25-S4): the owner and the administrators of the space (DEC-257), nobody else.
// A viewer the circuit cannot name, or a failed read of the permission, answers «no» — never a wider answer than the rule gives.
public interface IClientNoteAccess
{
    Task<bool> CanAccessAsync(TenantId space, PlatformActorId? viewer, CancellationToken cancellationToken);
}
