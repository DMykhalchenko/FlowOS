using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;

namespace FlowOS.Web.Telegram;

public interface ITelegramAdminClient
{
    Task<TelegramBotStatusDto> GetStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken);
    Task<ConnectTelegramBotResult> ConnectAsync(TenantId tenantId, string botToken, string webhookBaseUrl, CancellationToken cancellationToken);
    Task<DisconnectTelegramBotResult> DisconnectAsync(TenantId tenantId, CancellationToken cancellationToken);
}

public sealed class TelegramAdminClient : ITelegramAdminClient
{
    private readonly GetTelegramBotStatusHandler _getStatus;
    private readonly ConnectTelegramBotHandler _connect;
    private readonly DisconnectTelegramBotHandler _disconnect;

    public TelegramAdminClient(
        GetTelegramBotStatusHandler getStatus,
        ConnectTelegramBotHandler connect,
        DisconnectTelegramBotHandler disconnect)
    {
        _getStatus = getStatus;
        _connect = connect;
        _disconnect = disconnect;
    }

    public Task<TelegramBotStatusDto> GetStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken)
        => _getStatus.HandleAsync(new GetTelegramBotStatusQuery(tenantId, webhookBaseUrl), cancellationToken);

    public Task<ConnectTelegramBotResult> ConnectAsync(TenantId tenantId, string botToken, string webhookBaseUrl, CancellationToken cancellationToken)
        => _connect.HandleAsync(new ConnectTelegramBotCommand(tenantId, botToken, webhookBaseUrl), cancellationToken);

    public Task<DisconnectTelegramBotResult> DisconnectAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _disconnect.HandleAsync(new DisconnectTelegramBotCommand(tenantId), cancellationToken);
}
