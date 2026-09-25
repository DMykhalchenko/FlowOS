// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Feed;

namespace FlowOS.Tests.Component;

// #6257 — records what the feed asked to mark read, and runs the test's own effect when it does (the way
// a real mark lowers what the store counts next).
internal sealed class RecordingFeedReadState : IFeedReadState
{
    public List<string> CellsMarked { get; } = [];
    public List<Guid> RowsMarked { get; } = [];
    public Action? OnMarked { get; set; }

    public Task<IReadOnlyDictionary<string, int?>> GetCountsAsync(
        PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> cellIds, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyDictionary<string, int?>>(new Dictionary<string, int?>());

    public Task<bool> MarkCellReadAsync(PlatformActorId actorId, TenantId? tenantId, string cellId, CancellationToken cancellationToken)
    {
        CellsMarked.Add(cellId);
        OnMarked?.Invoke();
        return Task.FromResult(true);
    }

    public Task<bool> MarkRowReadAsync(PlatformActorId actorId, Guid rowId, CancellationToken cancellationToken)
    {
        RowsMarked.Add(rowId);
        OnMarked?.Invoke();
        return Task.FromResult(true);
    }
}
