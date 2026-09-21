// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Modules.Platform.Application.Audit;

public sealed record RecordPlatformAdminLookupCommand(
    string Operator,
    PlatformAdminLookupKind Kind,
    IReadOnlyList<Guid> MatchedAccountIds);

/// <summary>
/// Writes the audit row for one lookup. The caller returns a result to the operator only AFTER this
/// succeeds: an unaudited read of a person is exactly what the record exists to prevent, so a failure here
/// must fail the lookup rather than be swallowed.
/// </summary>
public sealed class RecordPlatformAdminLookupHandler
{
    private readonly IPlatformAdminLookupAuditRepository _repository;

    public RecordPlatformAdminLookupHandler(IPlatformAdminLookupAuditRepository repository) => _repository = repository;

    public async Task HandleAsync(RecordPlatformAdminLookupCommand command, CancellationToken cancellationToken)
    {
        var audit = PlatformAdminLookupAudit.Record(
            command.Operator, command.Kind, command.MatchedAccountIds, DateTimeOffset.UtcNow);
        await _repository.AddAsync(audit, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
