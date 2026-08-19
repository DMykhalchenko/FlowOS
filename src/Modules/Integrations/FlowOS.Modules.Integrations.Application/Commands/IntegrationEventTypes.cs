// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.Commands;

public static class IntegrationEventTypes
{
    public const string TenantIntegrationViewed = "TenantIntegrationViewed";
    public const string TenantIntegrationDisabled = "TenantIntegrationDisabled";
    public const string Connected = "Connected";
    public const string Disconnected = "Disconnected";
    public const string TokenRefreshed = "TokenRefreshed";
    public const string Revoked = "Revoked";
    public const string WebhookReceived = "WebhookReceived";
    public const string WebhookFailed = "WebhookFailed";
    public const string AuthFailed = "AuthFailed";
}
