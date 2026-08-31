// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Application;

/// #4823 / ADR-0005 — the platform bot's configuration. **Configuration, not a database row**, and that is
/// the difference from <c>TelegramBotConfig</c> rather than an oversight: a studio's bot is self-served,
/// so its token must live where a studio can set it; the platform bot is "FlowOS-operated, single
/// instance" (ADR-0005), so its token is an operator secret like any other and belongs with the rest of
/// them. A table would also have to answer "which row is the real one", a question a single instance
/// should not have.
public sealed class PlatformTelegramBotOptions
{
    public const string SectionName = "Telegram:PlatformBot";

    /// <summary>Bot API token. Absent → the platform bot is simply off, which is the state every stand is
    /// in until an operator sets it, and must never be an exception on a request path.</summary>
    public string? BotToken { get; set; }

    /// <summary>The opaque segment in the webhook URL. Distinct from the secret below: this one is public
    /// (it is in a URL Telegram calls), the other one never leaves the two ends.</summary>
    public string? WebhookToken { get; set; }

    /// <summary>Sent by Telegram in <c>X-Telegram-Bot-Api-Secret-Token</c>, compared in constant time —
    /// the same contract the per-tenant webhook already honours.</summary>
    public string? WebhookSecret { get; set; }

    /// <summary>The bot's @username, used to build the deep link a person taps. Without it there is a bot
    /// but no door to it.</summary>
    public string? BotUsername { get; set; }

    /// <summary>Every part must be present. A half-configured bot is worse than none: it produces deep
    /// links to a bot that cannot answer, or a webhook that authenticates nothing.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(BotToken)
        && !string.IsNullOrWhiteSpace(WebhookToken)
        && !string.IsNullOrWhiteSpace(WebhookSecret)
        && !string.IsNullOrWhiteSpace(BotUsername);
}
