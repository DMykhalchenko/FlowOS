// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Web.Messenger;

/// The settings row's view of the person's own Facebook/Instagram bindings on the FlowOS-operated platform
/// Page (#7121, DEC-167). Keyed on the person alone — no tenant, no studio.
public interface IPlatformMessengerConnectClient
{
    /// Both surfaces, always Facebook then Instagram. Never mints anything.
    Task<IReadOnlyList<PlatformMessengerSurfaceState>> GetAsync(Guid actorId, CancellationToken cancellationToken);

    /// The explicit «Підключити»: mints a code and returns the deep link that carries it. Throws the domain's
    /// own rejection (`messenger.platform_page.not_configured`) when the surface is not configured — the caller
    /// wraps it in `DomainAction`, as every other settings action does.
    Task<string> ConnectAsync(Guid actorId, MessengerSurface surface, CancellationToken cancellationToken);

    Task DisconnectAsync(Guid actorId, MessengerSurface surface, CancellationToken cancellationToken);
}
