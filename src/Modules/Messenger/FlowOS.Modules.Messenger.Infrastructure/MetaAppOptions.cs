namespace FlowOS.Modules.Messenger.Infrastructure;

// DEC-064 — one shared FlowOS Meta App for every tenant (docs/operations/meta-integrations-setup.md
// §Step 4 names the same "Meta:AppId"/"Meta:AppSecret" keys already used for Facebook login; this
// adapter reuses that section rather than inventing a parallel "Messenger:" credential namespace).
public sealed class MetaAppOptions
{
    public string AppId { get; init; } = string.Empty;
    public string AppSecret { get; init; } = string.Empty;
    public string GraphApiBaseUrl { get; init; } = "https://graph.facebook.com/v19.0";

    // #3858 — the value FlowOS itself picks when configuring the webhook subscription in the Meta App
    // dashboard; Meta echoes it back on the one-time GET handshake (`hub.verify_token`) before it will
    // deliver any POST. Distinct from AppSecret, which signs POST bodies (DEC-065) — this token proves
    // nothing about a delivered payload, only that whoever configured the subscription knew this value.
    public string WebhookVerifyToken { get; init; } = string.Empty;
}
