// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Domain.Errors;

public static class IntegrationErrors
{
    public const string ProviderCapabilityMismatch = "integration.provider_capability_mismatch";
    public const string AccountNotConnected = "integration.account_not_connected";
    public const string OAuthStateInvalid = "integration.oauth_state_invalid";
    public const string OAuthStateExpired = "integration.oauth_state_expired";
    public const string IntegrationNotActive = "integration.not_active";
    public const string IntegrationNotDegraded = "integration.not_degraded";
    // TRC-INT-005 (#4408) — Deleted is terminal: a session's calendar-sync record does not come back
    // once the session itself was cancelled and its Google event removed.
    public const string CalendarSyncRecordDeleted = "integration.calendar_sync_record_deleted";

    private static readonly IReadOnlyDictionary<ExternalProvider, IReadOnlySet<ExternalCapability>> AllowedCapabilities =
        new Dictionary<ExternalProvider, IReadOnlySet<ExternalCapability>>
        {
            [ExternalProvider.Google] = new HashSet<ExternalCapability>
            {
                ExternalCapability.SocialLogin,
                ExternalCapability.CalendarSync,
                ExternalCapability.Analytics,
                ExternalCapability.WebhookEvents,
            },
            [ExternalProvider.Meta] = new HashSet<ExternalCapability>
            {
                ExternalCapability.SocialLogin,
                ExternalCapability.Messaging,
                ExternalCapability.AdsConversion,
                ExternalCapability.BusinessProfile,
                ExternalCapability.LeadImport,
                ExternalCapability.WebhookEvents,
            },
        };

    public static bool IsCapabilityAllowed(ExternalProvider provider, ExternalCapability capability)
        => AllowedCapabilities.TryGetValue(provider, out var caps) && caps.Contains(capability);

    public static void ThrowIfProviderCapabilityMismatch(ExternalProvider provider, ExternalCapability capability)
    {
        if (!IsCapabilityAllowed(provider, capability))
            throw new InvalidOperationException(ProviderCapabilityMismatch);
    }
}
