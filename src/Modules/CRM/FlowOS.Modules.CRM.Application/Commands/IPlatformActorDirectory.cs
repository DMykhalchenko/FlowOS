// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.CRM.Application.Commands;

// #12862 — whether a platform actor still has an account. CRM never reaches into Identity itself; the Web composition root answers.
// An erased account (its row kept, DEC-303) still exists here: only an actor with no row at all is «gone».
public interface IPlatformActorDirectory
{
    Task<bool> ExistsAsync(PlatformActorId actor, CancellationToken cancellationToken);
}
