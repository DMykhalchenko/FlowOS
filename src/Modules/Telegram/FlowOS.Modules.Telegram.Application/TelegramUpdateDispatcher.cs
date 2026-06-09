using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application;

public sealed class TelegramUpdateDispatcher
{
    private readonly IEnumerable<ITelegramUpdateHandler> _handlers;

    public TelegramUpdateDispatcher(IEnumerable<ITelegramUpdateHandler> handlers)
    {
        _handlers = handlers;
    }

    public async Task DispatchAsync(TenantId tenantId, TelegramUpdate update, CancellationToken cancellationToken)
    {
        foreach (var handler in _handlers)
        {
            if (!handler.CanHandle(update))
                continue;

            await handler.HandleAsync(tenantId, update, cancellationToken);
            return;
        }
    }
}
