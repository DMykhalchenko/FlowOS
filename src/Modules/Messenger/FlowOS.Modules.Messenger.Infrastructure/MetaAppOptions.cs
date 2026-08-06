namespace FlowOS.Modules.Messenger.Infrastructure;

// DEC-064 — one shared FlowOS Meta App for every tenant (docs/operations/meta-integrations-setup.md
// §Step 4 names the same "Meta:AppId"/"Meta:AppSecret" keys already used for Facebook login; this
// adapter reuses that section rather than inventing a parallel "Messenger:" credential namespace).
public sealed class MetaAppOptions
{
    public string AppId { get; init; } = string.Empty;
    public string AppSecret { get; init; } = string.Empty;
    public string GraphApiBaseUrl { get; init; } = "https://graph.facebook.com/v19.0";
}
