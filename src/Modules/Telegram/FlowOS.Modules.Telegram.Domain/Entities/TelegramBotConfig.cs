using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Domain.Entities;

public sealed class TelegramBotConfig : ITenantOwned
{
    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }

    /// <summary>Opaque token embedded in the webhook URL path. Identifies the tenant without exposing TenantId.</summary>
    public string WebhookToken { get; private set; } = string.Empty;

    /// <summary>Secret sent by Telegram in X-Telegram-Bot-Api-Secret-Token header. Used for constant-time validation.</summary>
    public string WebhookSecret { get; private set; } = string.Empty;

    /// <summary>Bot API token used for outbound API calls (sending messages). Stored encrypted at rest via tenant key.</summary>
    public string BotToken { get; private set; } = string.Empty;

    public string DefaultLocale { get; private set; } = "en";
    public IReadOnlyList<string> EnabledCommands { get; private set; } = [];
    public bool IsEnabled { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    private TelegramBotConfig() { }

    public static TelegramBotConfig Create(
        TenantId tenantId,
        string webhookToken,
        string webhookSecret,
        string botToken,
        string defaultLocale,
        IReadOnlyList<string> enabledCommands,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(webhookToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(webhookSecret);
        ArgumentException.ThrowIfNullOrWhiteSpace(botToken);
        return new TelegramBotConfig
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            WebhookToken = webhookToken,
            WebhookSecret = webhookSecret,
            BotToken = botToken,
            DefaultLocale = defaultLocale,
            EnabledCommands = enabledCommands,
            IsEnabled = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
    }

    public void Disable(DateTimeOffset now)
    {
        IsEnabled = false;
        UpdatedAtUtc = now;
    }

    public void Reconnect(string botToken, string webhookToken, string webhookSecret, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(botToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(webhookToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(webhookSecret);
        BotToken = botToken;
        WebhookToken = webhookToken;
        WebhookSecret = webhookSecret;
        IsEnabled = true;
        UpdatedAtUtc = now;
    }
}
