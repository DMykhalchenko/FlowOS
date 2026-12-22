// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Web.Messenger;

/// One row per surface, always both — a tenant with no connection for a surface says so explicitly
/// (AC2: honest absence, never silence) rather than omitting the row.
/// <param name="StatusCode">"Connected" | "Degraded" | "NotConnected" — never the disconnected-vs-never-
/// connected distinction, which the repository does not expose and the settings row does not need.</param>
/// <param name="PageName">Meta v2 L2 (#10243): which Page is connected — null for a connection made before #10247 stored it.</param>
/// <param name="Username">The Instagram @username, Instagram surface only.</param>
public sealed record MessengerPageStatusDto(
    MessengerSurface Surface,
    string StatusCode,
    string? DegradeReason,
    string? PageName = null,
    string? Username = null,
    DateTimeOffset? ConnectedAtUtc = null);

public interface IMessengerAdminClient
{
    Task<IReadOnlyList<MessengerPageStatusDto>> GetStatusAsync(Guid tenantId, CancellationToken cancellationToken);

    /// Disconnects the tenant's connection for this surface. Returns false when there was nothing to disconnect.
    Task<bool> DisconnectAsync(Guid tenantId, MessengerSurface surface, CancellationToken cancellationToken);
}
