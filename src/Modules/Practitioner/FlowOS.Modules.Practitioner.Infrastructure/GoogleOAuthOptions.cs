// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Infrastructure;

// One shared FlowOS Google OAuth client for every practitioner (Pattern B is platform-scoped — there is
// no per-tenant credential to bind against), bound from the "GoogleOAuth" configuration section
// (PractitionerInfrastructureExtensions). Same DEC-064 discipline as Messenger's MetaAppOptions: one
// options class per provider integration, deployment-configured, never committed.
public sealed class GoogleOAuthOptions
{
    public string ClientId { get; init; } = string.Empty;
    public string ClientSecret { get; init; } = string.Empty;
}
