// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Infrastructure.Zoom;

// The "Zoom" configuration section; the key names are the ones zoom-integrations-setup.md reserves. Empty
// ClientId / ClientSecret means the app is not configured — the connect endpoint says so instead of sending
// an empty client_id to Zoom.
public sealed class ZoomOptions
{
    public string ClientId { get; init; } = string.Empty;
    public string ClientSecret { get; init; } = string.Empty;

    // The app's webhook Secret Token (Marketplace → the app → Access); verifies every delivery and answers the endpoint validation. Empty: /webhooks/zoom answers 503.
    public string WebhookSecretToken { get; init; } = string.Empty;
}
