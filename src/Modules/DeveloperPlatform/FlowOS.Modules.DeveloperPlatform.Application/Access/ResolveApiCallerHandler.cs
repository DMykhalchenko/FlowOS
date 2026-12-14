// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Access;

namespace FlowOS.Modules.DeveloperPlatform.Application.Access;

// ADR-0028 §1: every request reads the token and its installation, so a revoke takes effect on the next one. No cache.
public sealed class ResolveApiCallerHandler(IApiAccessStore access, ITenantAppInstallationRepository installations, TimeProvider clock)
{
    public async Task<ApiCaller?> HandleAsync(string accessToken, CancellationToken cancellationToken)
    {
        var token = await access.FindTokenAsync(OpaqueSecret.HashOf(accessToken), cancellationToken).ConfigureAwait(false);
        if (token is null || token.Kind != ApiTokenKind.Access || !token.IsUsableAt(clock.GetUtcNow()))
            return null;
        var installation = await installations.FindAsync(token.InstallationId, cancellationToken).ConfigureAwait(false);
        return installation is { IsLive: true }
            ? new ApiCaller(installation.TenantId, installation.AppId, installation.Id, installation.Scopes.ToList())
            : null;
    }
}
