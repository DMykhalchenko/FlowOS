// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Application;

namespace FlowOS.Web.Telegram;

/// Whether this person's Telegram is connected, and the deep link that would connect it.
/// <param name="DeepLink">Null when the studio has no working bot — there is nothing to connect TO.</param>
public sealed record TelegramConnectionDto(bool IsConnected, string? DeepLink);

public interface ITelegramConnectClient
{
    Task<TelegramConnectionDto> GetAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    /// Disconnects. Returns false when there was nothing to disconnect.
    Task<bool> DisconnectAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    /// #4514 — the reverse of the Connect deep-link: adopts the Pending binding named by a code the
    /// bot's own /start reply carried. Throws the domain's dot-namespaced rejection straight through
    /// (unknown/expired/already-used/cross-tenant code) — same contract as DisconnectAsync above.
    Task AdoptAsync(Guid tenantId, Guid actorId, string code, CancellationToken cancellationToken);

    /// #5319 — whether this person's PLATFORM Telegram binding (DEC-101/ADR-0005, the phone-door
    /// verification flow, DEC-122 (channel order reversed by DEC-152)) is active. Deliberately takes no <c>tenantId</c>: this is
    /// <see cref="FlowOS.BuildingBlocks.Domain.Platform.IPlatformOwned"/> data, asked for the one case
    /// where no tenant has been resolved at all — never a substitute for <see cref="GetAsync"/>, which
    /// answers the tenant-scoped delivery question this does not.
    Task<bool> HasActivePlatformBindingAsync(Guid actorId, CancellationToken cancellationToken);
}
