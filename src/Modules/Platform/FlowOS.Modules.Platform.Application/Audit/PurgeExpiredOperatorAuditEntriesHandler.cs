// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Modules.Platform.Application.Audit;

/// <summary>
/// The retention sweep (ADR-0022 §4) — the trail's only delete path, and so itself recorded in it. A sweep
/// that deleted nothing writes nothing: one daily "deleted 0" row would bury the entries the trail exists for.
/// </summary>
public sealed class PurgeExpiredOperatorAuditEntriesHandler
{
    private readonly IOperatorAuditRepository _repository;

    public PurgeExpiredOperatorAuditEntriesHandler(IOperatorAuditRepository repository) => _repository = repository;

    public async Task<int> HandleAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var cutoff = now - OperatorAuditRetention.Period;
        var deleted = await _repository.DeleteOlderThanAsync(cutoff, cancellationToken).ConfigureAwait(false);
        if (deleted > 0)
        {
            _repository.Add(OperatorAuditEntry.RecordRetentionSweep(deleted, cutoff, now));
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return deleted;
    }
}
