// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Web.Notifications;

// One DI scope per operation: the circuit's DbContext is shared by every component on screen (ADR-0014).
public sealed class CountdownClient : ICountdownClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public CountdownClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<CountdownThreshold> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider
            .GetRequiredService<GetCountdownPreferenceHandler>()
            .HandleAsync(new GetCountdownPreferenceQuery(actorId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SetAsync(PlatformActorId actorId, CountdownThreshold threshold, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider
            .GetRequiredService<SetCountdownPreferenceHandler>()
            .HandleAsync(new SetCountdownPreferenceCommand(actorId, threshold), cancellationToken)
            .ConfigureAwait(false);
    }
}
