// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Web.Relationships;

public interface IClientRelationshipsClient
{
    Task<IReadOnlyList<ClientRelationshipSummary>> GetOwnRelationshipsAsync(
        PlatformActorId teacherId, CancellationToken cancellationToken);

    Task SetVisibilityAsync(
        PlatformActorId teacherId, PlatformActorId clientActorId, bool hidden, CancellationToken cancellationToken);
}

// SCOPE ISOLATION (ADR-0014, #2453) — every operation resolves its handler from a fresh DI child scope,
// like TrustLedgerClient/StudioSettingsClient, so this body racing a settings-ring neighbour never shares
// (and races on) the one circuit-scoped DbContext.
public sealed class ClientRelationshipsClient : IClientRelationshipsClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ClientRelationshipsClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<ClientRelationshipSummary>> GetOwnRelationshipsAsync(
        PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        // #4577 — the settings body shows a hidden client too (with its toggle reflecting Hidden=true), so
        // the teacher can find and un-hide it; IncludeHidden: false is for a future consumer that projects
        // only the visible set.
        return await scope.ServiceProvider.GetRequiredService<GetClientRelationshipsForTeacherHandler>()
            .HandleAsync(new GetClientRelationshipsForTeacherQuery(teacherId, IncludeHidden: true), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SetVisibilityAsync(
        PlatformActorId teacherId, PlatformActorId clientActorId, bool hidden, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetTeacherClientVisibilityHandler>()
            .HandleAsync(new SetTeacherClientVisibilityCommand(teacherId, clientActorId, hidden), cancellationToken)
            .ConfigureAwait(false);
    }
}
