// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Telegram;

public interface ITelegramAdminClient
{
    Task<TelegramBotStatusDto> GetStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken);
    Task<ConnectTelegramBotResult> ConnectAsync(TenantId tenantId, string botToken, string webhookBaseUrl, CancellationToken cancellationToken);
    Task<DisconnectTelegramBotResult> DisconnectAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<string> IssueGroupLinkCodeAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TelegramAnnouncementChannelDto>> ListAnnouncementChannelsAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task RevokeAnnouncementChannelAsync(TenantId tenantId, TelegramAnnouncementChannelId channelId, PlatformActorId revokedByActorId, CancellationToken cancellationToken);
}
