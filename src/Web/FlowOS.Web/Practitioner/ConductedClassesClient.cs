// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Web.Practitioner;

/// <summary>How many classes a teacher has held through the platform — the «Проведено N занять на FlowOS» line of /p/{slug} (#10318). A person's tally, never a studio's (the same read the profile hero uses).</summary>
public interface IConductedClassesClient
{
    /// <summary>The count of conducted occurrences; 0 when the teacher has held none, which the page says nothing about rather than «0».</summary>
    Task<int> CountAsync(Guid actorId, CancellationToken cancellationToken);
}

/// <summary>One fresh scope per read (ADR-0014).</summary>
internal sealed class ConductedClassesClient(IServiceScopeFactory scopeFactory) : IConductedClassesClient
{
    public async Task<int> CountAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetConductedClassCountQueryHandler>()
            .HandleAsync(new GetConductedClassCountQuery(TrustSubjectRef.From(new PlatformActorId(actorId))), cancellationToken)
            .ConfigureAwait(false);
    }
}
