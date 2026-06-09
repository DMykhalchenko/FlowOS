namespace FlowOS.Modules.Telegram.Domain.ValueObjects;

public readonly record struct TelegramBindingId(Guid Value)
{
    public static TelegramBindingId New() => new(Guid.NewGuid());
}
