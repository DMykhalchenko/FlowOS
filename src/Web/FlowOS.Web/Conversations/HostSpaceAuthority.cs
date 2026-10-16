// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Attendance;

namespace FlowOS.Web.Conversations;

/// <summary>
/// <see cref="ISpaceAuthority"/> over what exists today (DEC-257 item 3, D24-Q21): a studio has one role, <c>FlowOSRoles.Host</c>,
/// and no second person, so «owner or administrator» is «a Host account of that tenant» — answered by the one Web class that reads
/// Identity. When «Доступи» exist (#7435) the implementation changes and no caller does. It lives in <c>Web</c> because only
/// <c>Web</c> references every module and may read Identity; the contract is declared in the kernel so that <c>Conversations</c>,
/// which references nothing else, can ask.
/// </summary>
public sealed class HostSpaceAuthority : ISpaceAuthority
{
    private readonly ITenantHostResolver _hosts;

    public HostSpaceAuthority(ITenantHostResolver hosts) => _hosts = hosts;

    public Task<bool> IsOwnerOrAdminAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken) =>
        _hosts.IsHostOfTenantAsync(space, actor, cancellationToken);
}
