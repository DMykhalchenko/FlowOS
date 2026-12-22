// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.DeviceSessions;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.DeviceSessions;

internal sealed class ConfiguredFirstPartyClientRegistry(IOptions<FirstPartyClientsOptions> options) : IFirstPartyClientRegistry
{
    public bool IsClient(string clientId)
        => !string.IsNullOrWhiteSpace(clientId) && options.Value.Clients.Any(c => string.Equals(c.ClientId, clientId, StringComparison.Ordinal));

    public bool IsRegistered(string clientId, string redirectUri)
        => !string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(redirectUri)
           && Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
           && options.Value.Clients.Any(c => string.Equals(c.ClientId, clientId, StringComparison.Ordinal)
               && c.RedirectUris.Contains(redirectUri, StringComparer.Ordinal));
}
