// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Queries;

namespace FlowOS.Web.Messenger;

// Meta v2 L1 (#10243) — a teacher's confirmed Instagram, for the «Викладання» → «Instagram» sheet and the «Зв'язок» of /p/{slug}.
public interface IPractitionerInstagramClient
{
    /// <summary>The confirmed account, or null when the person has none connected.</summary>
    Task<PractitionerInstagramView?> GetAsync(Guid actorId, CancellationToken cancellationToken);

    /// <summary>False when there was nothing to disconnect.</summary>
    Task<bool> DisconnectAsync(Guid actorId, CancellationToken cancellationToken);
}

// Each call resolves a FRESH DI child scope, never the circuit's, so it cannot race the shared DbContext (ADR-0014, #2453).
public sealed class PractitionerInstagramClient : IPractitionerInstagramClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PractitionerInstagramClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<PractitionerInstagramView?> GetAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetPractitionerInstagramHandler>()
            .HandleAsync(new GetPractitionerInstagramQuery(new PlatformActorId(actorId)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> DisconnectAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DisconnectPractitionerInstagramHandler>()
            .HandleAsync(new DisconnectPractitionerInstagramCommand(new PlatformActorId(actorId)), cancellationToken)
            .ConfigureAwait(false);
    }
}
