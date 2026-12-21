// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

internal static class FlowClaimTypes
{
    internal const string TenantIdSnakeCase = "tenant_id";
    internal const string TenantIdCamelCase = "tenantId";
    internal const string PlatformActorId = "platform_actor_id";
    internal const string StudioName = "studio_name";

    // #5137 — present ONLY when the phone is confirmed, so absence is the gated state. Never read it
    // to RELEASE someone from the key gate: it is issued at sign-in, and the confirmation arrives on a
    // Telegram webhook, a different request that cannot re-issue this person's cookie. The database
    // answers "release?"; this claim only answers "hold?".
    internal const string PhoneConfirmed = "phone_confirmed";

    // #10222 / DEC-401 — a review account inside its window: lets it past the account-key gate with no phone. Mirrors FlowOsUserClaimsPrincipalFactory.
    internal const string ReviewExemption = "review_exemption";

    // DEC-432 (#12166) — an account whose key is an e-mail or a Telegram id, and confirmed: lets it past the account-key gate with no phone. Present only while
    // Release.Account.KeyWithoutPhone is on, so its absence is the gated state, as for the two above. Mirrors FlowOsUserClaimsPrincipalFactory.
    internal const string AccountKeyConfirmed = "account_key_confirmed";
}
