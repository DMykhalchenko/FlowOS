// SPDX-License-Identifier: Apache-2.0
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
    /// <summary>
    /// What was advertised to Telegram for this tenant at connect time.
    /// </summary>
    /// <remarks>
    /// A RECORD, not a control (#3053). It cannot enable or disable anything: which commands the
    /// bot answers is decided by which <c>ITelegramUpdateHandler</c>s are registered, and the menu
    /// published to Telegram is derived from those same handlers. Writing a value here changes
    /// nothing — it previously sat empty on every tenant while looking exactly like the knob that
    /// would.
    ///
    /// It is kept because "what did we tell Telegram for this tenant?" is a real question when a
    /// bot's menu disagrees with the code, and the answer is otherwise unrecoverable. It is a
    /// snapshot: a tenant connected before a new command shipped keeps the older list until it
    /// reconnects, which is the honest meaning of the field rather than a defect in it.
    /// </remarks>
    public IReadOnlyList<string> EnabledCommands => _enabledCommands;
    private List<string> _enabledCommands = [];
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
            _enabledCommands = [.. enabledCommands],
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

    /// <summary>
    /// Re-points an existing config at a freshly connected bot.
    /// </summary>
    /// <remarks>
    /// Takes the SAME arguments as <see cref="Create"/> and must leave the config in the same
    /// state, because both describe one thing: a bot that was just connected. They diverged once
    /// (#3064) — #3053 added the locale and advertised-command writes to <c>Create</c> only, so
    /// every tenant that already had a bot reconnected without them, which is every tenant after
    /// its first connect. The signatures are kept parallel deliberately: the next field added to
    /// one will not compile until it is handled in the other.
    /// </remarks>
    public void Reconnect(
        string botToken,
        string webhookToken,
        string webhookSecret,
        string defaultLocale,
        IReadOnlyList<string> enabledCommands,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(botToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(webhookToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(webhookSecret);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultLocale);
        BotToken = botToken;
        WebhookToken = webhookToken;
        WebhookSecret = webhookSecret;
        DefaultLocale = defaultLocale;
        _enabledCommands = [.. enabledCommands];
        IsEnabled = true;
        UpdatedAtUtc = now;
    }
}
