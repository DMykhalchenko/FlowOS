// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

// #7477, DEC-273 (D26-C3, D26-K1) — the banners a person closed with ✕ «Сховати» in «Актуальне»: kept on the person, so a closed banner stays closed on every device until the next event.
public interface IHiddenBannerClient
{
    Task<IReadOnlyList<HiddenBannerDto>> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task HideAsync(PlatformActorId actorId, HiddenBannerKind kind, Guid slotId, DateTimeOffset? alarmSinceUtc, CancellationToken cancellationToken);
}

// One DI scope per operation: the circuit's DbContext is shared by every component on screen (ADR-0014).
public sealed class HiddenBannerClient : IHiddenBannerClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public HiddenBannerClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<HiddenBannerDto>> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider
            .GetRequiredService<GetHiddenBannersHandler>()
            .HandleAsync(new GetHiddenBannersQuery(actorId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task HideAsync(PlatformActorId actorId, HiddenBannerKind kind, Guid slotId, DateTimeOffset? alarmSinceUtc, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider
            .GetRequiredService<HideBannerHandler>()
            .HandleAsync(new HideBannerCommand(actorId, kind, slotId, alarmSinceUtc), cancellationToken)
            .ConfigureAwait(false);
    }
}
