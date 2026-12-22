// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// SCOPE ISOLATION (ADR-0014, #2453) — every operation resolves its handler from a fresh DI child scope,
// like ClientRelationshipsClient/TrustLedgerClient/StudioSettingsClient, so this body racing a feed-page
// neighbour never shares (and races on) the one circuit-scoped DbContext.
public sealed class TeacherStudentEdgeClient : ITeacherStudentEdgeClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public TeacherStudentEdgeClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task EstablishAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<EstablishTeacherEdgeHandler>()
            .HandleAsync(new EstablishTeacherEdgeCommand(teacherId, studentId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SeverAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SeverTeacherEdgeHandler>()
            .HandleAsync(new SeverTeacherEdgeCommand(teacherId, studentId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PlatformActorId>> GetStudentsAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetStudentsForTeacherHandler>()
            .HandleAsync(new GetStudentsForTeacherQuery(teacherId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> HasOpenChannelAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IsOpenTeacherEdgeHandler>()
            .HandleAsync(new IsOpenTeacherEdgeQuery(teacherId, studentId), cancellationToken)
            .ConfigureAwait(false);
    }
}
