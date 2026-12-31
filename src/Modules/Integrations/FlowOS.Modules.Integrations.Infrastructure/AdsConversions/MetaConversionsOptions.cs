// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Infrastructure.AdsConversions;

// The "MetaConversions" configuration section. No secret here: every token is an owner's own and lives encrypted in the database.
public sealed class MetaConversionsOptions
{
    public string GraphApiBaseUrl { get; init; } = "https://graph.facebook.com/v25.0";
}
