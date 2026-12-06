// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Tests.Unit.Relationships.Domain;

internal sealed class FakeSpaceAuthority(params PlatformActorId[] administrators) : ISpaceAuthority
{
    public Task<bool> IsOwnerOrAdminAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken) =>
        Task.FromResult(administrators.Contains(actor));

    public Task<IReadOnlyList<PlatformActorId>> GetOwnersAndAdminsAsync(TenantId space, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PlatformActorId>>(administrators);

    public Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TenantId>>([]);
}
