// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Application.StudioApps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Modules.Platform.Application.Tenants;

namespace FlowOS.Web.DeveloperPlatform;

// The studio's own screen for the apps it installed (#13020): each call from a fresh scope (ADR-0014).
public sealed class StudioAppsClient(IServiceScopeFactory scopes, ILogger<StudioAppsClient> logger) : IStudioAppsClient
{
    public async Task<IReadOnlyList<StudioAppRow>> ListAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ListStudioAppsHandler>()
            .HandleAsync(actor, space, cancellationToken).ConfigureAwait(false);
    }

    // The space's name for the revoke question; empty when the space cannot be read.
    public async Task<string> SpaceNameAsync(TenantId space, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindAsync(space, cancellationToken).ConfigureAwait(false);
        return tenant?.Name ?? string.Empty;
    }

    public async Task<StudioAppDetail?> ReadAsync(PlatformActorId actor, TenantId space, AppInstallationId installation, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ReadStudioAppHandler>()
            .HandleAsync(actor, space, installation, cancellationToken).ConfigureAwait(false);
    }

    // False when the installation is not this space's (the handler refuses it by name); the access ends at once on true.
    public async Task<bool> RevokeAsync(PlatformActorId actor, TenantId space, AppInstallationId installation, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        try
        {
            await scope.ServiceProvider.GetRequiredService<RevokeStudioAppHandler>()
                .HandleAsync(actor, space, installation, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException ex)
        {
            logger.LogWarning("A studio app action was refused for space {Space}: {Code}", space, ex.Message);
            return false;
        }
    }

    public async Task<bool> ReportAsync(
        PlatformActorId actor, TenantId space, AppInstallationId installation, string description, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        try
        {
            await scope.ServiceProvider.GetRequiredService<ReportStudioAppHandler>()
                .HandleAsync(actor, space, installation, description, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException ex)
        {
            logger.LogWarning("A studio app action was refused for space {Space}: {Code}", space, ex.Message);
            return false;
        }
    }
}
