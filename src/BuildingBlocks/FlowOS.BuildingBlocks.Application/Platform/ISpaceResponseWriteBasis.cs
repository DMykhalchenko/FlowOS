// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// The write basis «відгукнувся на запит» (D52-X63d item 1, #12156): a teacher who answered «Відгукнутися» to a space's request for a
/// teacher and the space may write to each other — that space only, while the request is open and for 30 days after it ends. Declared in the
/// kernel so that <c>Conversations</c> can ask without referencing <c>Relationships</c>, which owns the fact. Asked on every send; nothing is cached.
/// </summary>
public interface ISpaceResponseWriteBasis
{
    Task<bool> RespondedToSpaceAsync(TenantId space, PlatformActorId teacher, CancellationToken cancellationToken);
}
