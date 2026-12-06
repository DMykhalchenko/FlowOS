// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Relationships.Application.Commands;

// Who may speak for a space in a request for a teacher (D52-X63c): its owner or an administrator, the same authority that reads its «Попит».
internal static class TeacherSeekAuthority
{
    public static async Task EnsureAsync(ISpaceAuthority authority, PlatformActorId actor, TenantId space, CancellationToken cancellationToken)
    {
        if (!await authority.IsOwnerOrAdminAsync(actor, space, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Relationships.TeacherSeekForbidden);
    }
}
