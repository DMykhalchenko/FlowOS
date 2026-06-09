using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using Telegram.Bot.Types;
using System.Text.Json;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal sealed class TelegramWebhookProcessor : ITelegramWebhookProcessor
{
    private readonly TelegramUpdateDispatcher _dispatcher;

    public TelegramWebhookProcessor(TelegramUpdateDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    public async Task ProcessAsync(string tenantToken, string rawJson, CancellationToken cancellationToken)
    {
        Update? update;
        try
        {
            update = JsonSerializer.Deserialize<Update>(rawJson);
        }
        catch (JsonException)
        {
            return;
        }

        if (update is null)
            return;

        // Tenant resolution is wired in #626; placeholder until then.
        var tenantId = TenantId.New();
        await _dispatcher.DispatchAsync(tenantId, TelegramUpdateMapper.Map(update), cancellationToken);
    }
}
