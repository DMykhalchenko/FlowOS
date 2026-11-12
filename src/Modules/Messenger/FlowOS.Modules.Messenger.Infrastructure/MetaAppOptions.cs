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

    // Meta v2 L0 (#10247) — the Graph API version is ONE value, here, and every URL (Graph calls and the login dialog) is built from it. Meta
    // retires a version two years after its successor ships and silently upgrades callers of an expired one, so a version nobody chose is how
    // v19.0 went on being «current» in this file after 2026-05-21. Override with Meta:GraphApiVersion; MetaGraphVersionTests fails ahead of the
    // expiry date below so the bump is a planned change and not a surprise.
    public const string DefaultGraphApiVersion = "v25.0";

    // Expiry of DefaultGraphApiVersion by Meta's rule (two years after the NEXT version's release: v26.0, 2026-07-29 → 2028-07-29, developers.facebook.com
    // /docs/graph-api/guides/versioning). Derived from that rule, not read from a Meta field — re-read the changelog when bumping.
    public static readonly DateOnly DefaultGraphApiVersionExpiresOn = new(2028, 7, 29);

    public string GraphApiVersion { get; init; } = DefaultGraphApiVersion;

    private readonly string? _graphApiBaseUrl;

    // An explicit Meta:GraphApiBaseUrl still wins (a test double, a proxy); otherwise it follows GraphApiVersion.
    public string GraphApiBaseUrl
    {
        get => _graphApiBaseUrl ?? $"https://graph.facebook.com/{GraphApiVersion}";
        init => _graphApiBaseUrl = value;
    }

    public string DialogBaseUrl => $"https://www.facebook.com/{GraphApiVersion}/dialog/oauth";

    // Meta v2 L2 (#10243, meta-integration-v2.md §3.4) — the id of the Facebook Login for Business configuration (Meta app → Facebook Login
    // for Business → Configurations) that names the assets and permissions and, set to a system-user token, makes the connect yield the
    // space's portfolio token instead of the admin's. Empty: the space connect falls back to a scope list with business_management, which
    // still sees portfolio-owned Pages but derives their tokens from the admin's user token. Meta:BusinessLoginConfigId.
    public string BusinessLoginConfigId { get; init; } = string.Empty;

    // Meta v2 L1 (#10243, §3.5) — Instagram API with Instagram Login, for a teacher's own professional account. Its app id and secret are
    // the INSTAGRAM ones of the Meta app (Instagram → API setup with Instagram login), not AppId/AppSecret above. Both empty: the teacher's
    // «Підключити Instagram» is refused in-app, as an unconfigured Meta app is (#3970). Meta:InstagramAppId / Meta:InstagramAppSecret.
    public string InstagramAppId { get; init; } = string.Empty;
    public string InstagramAppSecret { get; init; } = string.Empty;

    public bool IsInstagramLoginConfigured => !string.IsNullOrWhiteSpace(InstagramAppId) && !string.IsNullOrWhiteSpace(InstagramAppSecret);

    // Instagram Login lives on its own hosts. Overridable for a test double, like GraphApiBaseUrl.
    public string InstagramAuthorizeUrl { get; init; } = "https://www.instagram.com/oauth/authorize";
    public string InstagramTokenUrl { get; init; } = "https://api.instagram.com/oauth/access_token";

    private readonly string? _instagramGraphBaseUrl;

    public string InstagramGraphBaseUrl
    {
        get => _instagramGraphBaseUrl ?? $"https://graph.instagram.com/{GraphApiVersion}";
        init => _instagramGraphBaseUrl = value;
    }

    // #3858 — the value FlowOS itself picks when configuring the webhook subscription in the Meta App
    // dashboard; Meta echoes it back on the one-time GET handshake (`hub.verify_token`) before it will
    // deliver any POST. Distinct from AppSecret, which signs POST bodies (DEC-065) — this token proves
    // nothing about a delivered payload, only that whoever configured the subscription knew this value.
    public string WebhookVerifyToken { get; init; } = string.Empty;
}
