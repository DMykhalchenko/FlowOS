// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Messenger.Infrastructure;

// DEC-064 — one shared FlowOS Meta App for every tenant, bound from the "Meta" configuration section
// (MessengerInfrastructureExtensions).
//
// #3970 — this comment used to claim "Meta:AppId"/"Meta:AppSecret" were "the same keys already used for
// Facebook login". They are not: AddSocialProviders binds Auth:Social:Facebook:AppId, a DIFFERENT section
// (#3853 measured it). Two distinct keys therefore have to be set, and believing otherwise is how a
// deployment ends up with one of them populated and the other blank — which is exactly the state staging
// was in when the page-connect dialog went out with client_id= empty.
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
