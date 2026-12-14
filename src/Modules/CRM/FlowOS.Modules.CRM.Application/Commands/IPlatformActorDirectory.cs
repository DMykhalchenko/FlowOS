// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.CRM.Application.Commands;

// #12862 — whether a platform actor still has an account. CRM never reaches into Identity itself; the Web composition root answers.
// «Gone» is an actor with no account row at all and one whose account the person deleted (its row kept, DEC-303): a client linked to either points at
// nobody. Only a live account exists here.
public interface IPlatformActorDirectory
{
    Task<bool> ExistsAsync(PlatformActorId actor, CancellationToken cancellationToken);
}
