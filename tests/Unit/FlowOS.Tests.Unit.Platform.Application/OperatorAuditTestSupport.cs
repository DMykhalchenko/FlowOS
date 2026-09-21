// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Tests.Unit.Platform.Application;

// The audit trail's repository as a handler test sees it: entries STAGED by a change handler land in Entries
// and SaveCount says whether the handler (rather than its aggregate repository) committed them — a change
// handler must not, or the entry would leave the change's own transaction.
internal sealed class RecordingOperatorAuditRepository : IOperatorAuditRepository
{
    public List<OperatorAuditEntry> Entries { get; } = [];
    public int SaveCount { get; private set; }

    public void Add(OperatorAuditEntry entry) => Entries.Add(entry);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }

    public Task<bool> ExistsForSourceEventAsync(Guid sourceEventId, CancellationToken cancellationToken)
        => Task.FromResult(Entries.Any(e => e.SourceEventId == sourceEventId));

    public Task<IReadOnlyList<OperatorAuditEntry>> ListAsync(
        OperatorAuditFilter filter, int skip, int take, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<OperatorAuditEntry>>([.. Entries.Skip(skip).Take(take)]);

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);

    public OperatorAuditTrail Trail() => new(this);
}

internal static class TestOperator
{
    public static readonly OperatorContext Context = new(PlatformActorId.From(Guid.Parse("0a0a0a0a-0000-4000-8000-00000000c0de")), "test-corr");
}
