// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Hiding;
using FlowOS.Modules.Platform.Domain.Hiding;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeSubjectHidingStore : ISubjectHidingStore
{
    public List<SubjectHiding> Rows { get; } = [];
    public int SaveCount { get; private set; }

    public Task<SubjectHiding?> FindAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        Task.FromResult(Rows.FirstOrDefault(r => r.ActorId == actorId));

    public void Add(SubjectHiding hiding) => Rows.Add(hiding);

    public Task<IReadOnlySet<Guid>> CatalogueHiddenAmongAsync(IReadOnlyCollection<Guid> actorIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<Guid>>(Rows.Where(r => r.IsCatalogueHidden && actorIds.Contains(r.ActorId.Value)).Select(r => r.ActorId.Value).ToHashSet());

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
