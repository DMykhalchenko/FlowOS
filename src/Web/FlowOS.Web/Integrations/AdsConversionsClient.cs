// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Integrations.Application.AdsConversions;

namespace FlowOS.Web.Integrations;

// DEC-456 (#13976): the settings of Meta conversions for a space and for a teacher. Each operation resolves what it needs from a fresh child scope (ADR-0014).
public sealed class AdsConversionsClient(IServiceScopeFactory scopeFactory, IReleaseFlagGate flags, TimeProvider time) : IAdsConversionsClient
{
    public bool IsEnabled => flags.IsEnabled(ReleaseFlags.IntegrationsAdsConversions);

    public async Task<AdsConversionsView?> GetAsync(AdsConversionsOwner owner, CancellationToken cancellationToken)
    {
        if (!IsEnabled)
            return null;

        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        return owner.Space is { } space
            ? await services.GetRequiredService<GetSpaceAdsConversionsHandler>().HandleAsync(new GetSpaceAdsConversionsQuery(space, owner.Actor), cancellationToken).ConfigureAwait(false)
            : await services.GetRequiredService<GetTeacherAdsConversionsHandler>().HandleAsync(new GetTeacherAdsConversionsQuery(owner.Actor), cancellationToken).ConfigureAwait(false);
    }

    public async Task ConnectAsync(AdsConversionsOwner owner, string? datasetId, string? accessToken, CancellationToken cancellationToken)
    {
        if (!IsEnabled)
            throw new InvalidOperationException(DomainErrorCodes.AdsConversions.NotAllowed);

        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var now = time.GetUtcNow();
        if (owner.Space is { } space)
            await services.GetRequiredService<ConnectSpaceAdsConversionsHandler>().HandleAsync(new ConnectSpaceAdsConversionsCommand(space, owner.Actor, datasetId, accessToken, now), cancellationToken).ConfigureAwait(false);
        else
            await services.GetRequiredService<ConnectTeacherAdsConversionsHandler>().HandleAsync(new ConnectTeacherAdsConversionsCommand(owner.Actor, datasetId, accessToken, now), cancellationToken).ConfigureAwait(false);
    }

    // Works with the flag off as well: turning the feature off must not keep a token its owner wants gone.
    public async Task DisconnectAsync(AdsConversionsOwner owner, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var now = time.GetUtcNow();
        if (owner.Space is { } space)
            await services.GetRequiredService<DisconnectSpaceAdsConversionsHandler>().HandleAsync(new DisconnectSpaceAdsConversionsCommand(space, owner.Actor, now), cancellationToken).ConfigureAwait(false);
        else
            await services.GetRequiredService<DisconnectTeacherAdsConversionsHandler>().HandleAsync(new DisconnectTeacherAdsConversionsCommand(owner.Actor, now), cancellationToken).ConfigureAwait(false);
    }
}
