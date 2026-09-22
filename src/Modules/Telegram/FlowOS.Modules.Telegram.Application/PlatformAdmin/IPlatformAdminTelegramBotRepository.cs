// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Telegram.Application.PlatformAdmin;

/// <summary>
/// A studio's Telegram bot as an operator sees it: STATE ONLY. The bot token, the webhook token and secret,
/// the locale and the command list are not on this type, so no code path from it can leak one (#6029).
/// </summary>
/// <param name="IsEnabled">False once the studio (or a disconnect) turned the bot off.</param>
/// <param name="ConfiguredAtUtc">When the studio first connected a bot.</param>
/// <param name="DisabledAtUtc">Set only while <paramref name="IsEnabled"/> is false: when it was switched off.</param>
public sealed record StudioTelegramBot(bool IsEnabled, DateTimeOffset ConfiguredAtUtc, DateTimeOffset? DisabledAtUtc);

/// <summary>
/// The cross-tenant read behind the studio detail's «Telegram-бот» section. <see cref="CrossTenantReadAttribute"/>
/// keeps it reachable only from an <c>Application.PlatformAdmin</c> namespace (ADR-0022 §3).
/// </summary>
[CrossTenantRead]
public interface IPlatformAdminTelegramBotRepository
{
    /// <summary>The studio's bot, or null when none was ever configured — a fact, not «unknown».</summary>
    Task<StudioTelegramBot?> FindForStudioAsync(Guid studioId, CancellationToken cancellationToken);
}
