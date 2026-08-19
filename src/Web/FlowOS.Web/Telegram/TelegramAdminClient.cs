// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Telegram;

public interface ITelegramAdminClient
{
    Task<TelegramBotStatusDto> GetStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken);
    Task<ConnectTelegramBotResult> ConnectAsync(TenantId tenantId, string botToken, string webhookBaseUrl, CancellationToken cancellationToken);
    Task<DisconnectTelegramBotResult> DisconnectAsync(TenantId tenantId, CancellationToken cancellationToken);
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
}
