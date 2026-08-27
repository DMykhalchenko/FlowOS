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

// Each operation resolves its handler from a fresh DI child scope instead of constructor-injecting
// three of them, so an overlapping read from TelegramSettingsBody's own page never shares (and
// races on) the one circuit-scoped DbContext (#2453). See ADR-0014, StudioSettingsClient.
public sealed class TelegramAdminClient : ITelegramAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public TelegramAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<TelegramBotStatusDto> GetStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetTelegramBotStatusHandler>();
        return await handler.HandleAsync(new GetTelegramBotStatusQuery(tenantId, webhookBaseUrl), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConnectTelegramBotResult> ConnectAsync(TenantId tenantId, string botToken, string webhookBaseUrl, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ConnectTelegramBotHandler>();
        return await handler.HandleAsync(new ConnectTelegramBotCommand(tenantId, botToken, webhookBaseUrl), cancellationToken).ConfigureAwait(false);
    }

    public async Task<DisconnectTelegramBotResult> DisconnectAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DisconnectTelegramBotHandler>();
        return await handler.HandleAsync(new DisconnectTelegramBotCommand(tenantId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> IssueGroupLinkCodeAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<IssueTelegramGroupLinkCodeHandler>();
        return await handler.HandleAsync(new IssueTelegramGroupLinkCodeCommand(tenantId, actorId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TelegramAnnouncementChannelDto>> ListAnnouncementChannelsAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ListTelegramAnnouncementChannelsHandler>();
        return await handler.HandleAsync(new ListTelegramAnnouncementChannelsQuery(tenantId), cancellationToken).ConfigureAwait(false);
    }

    public async Task RevokeAnnouncementChannelAsync(TenantId tenantId, TelegramAnnouncementChannelId channelId, PlatformActorId revokedByActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RevokeTelegramAnnouncementChannelHandler>();
        await handler.HandleAsync(
            new RevokeTelegramAnnouncementChannelCommand(tenantId, channelId, revokedByActorId, RevokedByStudioHost),
            cancellationToken).ConfigureAwait(false);
    }

    // Matches TelegramConnectClient's RevokedByOwner — a fixed dot/underscore code, not free text
    // (the domain records the reason string as-is, so a UI-typed reason would leak untranslated prose
    // into the audit trail).
    private const string RevokedByStudioHost = "revoked_by_studio_host";
}
