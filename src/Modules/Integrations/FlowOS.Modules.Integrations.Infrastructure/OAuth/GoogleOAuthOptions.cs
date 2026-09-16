// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Infrastructure.OAuth;

// #3173 — bound from the SAME "GoogleOAuth" configuration section Practitioner's own GoogleOAuthOptions
// already uses (IntegrationsInfrastructureExtensions). Deliberate: this is the same registered Google
// Cloud OAuth client (project flowos-503815), just a second redirect URI on it, not a second app —
// reusing the section avoids provisioning a second literal secret and the exact "two keys, believed the
// same, one left blank" trap MetaAppOptions' own doc comment warns about for a different pair of
// sections. Cross-module type reference is still avoided (this module gets its own options class); only
// the config VALUE is shared. A dedicated section is a one-line change here if that's ever unwanted.
public sealed class GoogleOAuthOptions
{
    public string ClientId { get; init; } = string.Empty;
    public string ClientSecret { get; init; } = string.Empty;
}
