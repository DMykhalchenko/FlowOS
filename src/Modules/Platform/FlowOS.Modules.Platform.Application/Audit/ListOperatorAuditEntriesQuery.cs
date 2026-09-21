// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Modules.Platform.Application.Audit;

public sealed record ListOperatorAuditEntriesQuery(
    OperatorContext Operator, OperatorAuditFilter Filter, int Skip = 0, int Take = ListOperatorAuditEntriesQuery.DefaultPageSize)
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 200;
}

public sealed record OperatorAuditEntryDto(
    Guid Id,
    Guid ActorId,
    string? LegacyActor,
    string Action,
    OperatorAuditSubjectKind? SubjectKind,
    Guid? SubjectId,
    Guid? SubjectStudioId,
    string? Reason,
    string? SearchTerm,
    string? CorrelationId,
    DateTimeOffset OccurredAtUtc);

/// <param name="HasMore">True when rows exist past this page. A truncated list SAYS it is truncated
/// (#5973 DoD): a page that silently ends reads as "that is all of it".</param>
public sealed record OperatorAuditPage(IReadOnlyList<OperatorAuditEntryDto> Items, bool HasMore);

/// <summary>
/// Reads the trail. Viewing it is itself audited (ADR-0022; #5973 DoD) — an operator's interest in another
/// operator's activity is personal-data-adjacent — and the view entry is written BEFORE any row is read, so a
/// failed insert returns no data. Authorization (DEC-138: Support and above) is the caller's, at the door.
/// </summary>
public sealed class ListOperatorAuditEntriesHandler
{
    private readonly IOperatorAuditRepository _repository;

    public ListOperatorAuditEntriesHandler(IOperatorAuditRepository repository) => _repository = repository;

    public async Task<OperatorAuditPage> HandleAsync(ListOperatorAuditEntriesQuery query, CancellationToken cancellationToken)
    {
        var take = Math.Clamp(query.Take, 1, ListOperatorAuditEntriesQuery.MaxPageSize);
        var skip = Math.Max(query.Skip, 0);

        _repository.Add(OperatorAuditEntry.RecordOpen(
            query.Operator.Actor, OperatorAuditActions.AuditView, OperatorAuditSubjectKind.AuditLog,
            subjectId: null, subjectStudioId: null, query.Operator.CorrelationId, DateTimeOffset.UtcNow));
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // One row more than asked for: its presence, not a second COUNT query, is what says "there is more".
        var rows = await _repository.ListAsync(query.Filter, skip, take + 1, cancellationToken).ConfigureAwait(false);
        var items = rows.Take(take).Select(ToDto).ToList();
        return new OperatorAuditPage(items, HasMore: rows.Count > take);
    }

    private static OperatorAuditEntryDto ToDto(OperatorAuditEntry e) => new(
        e.Id, e.ActorId.Value, e.LegacyActor, e.Action, e.SubjectKind, e.SubjectId, e.SubjectStudioId,
        e.Reason, e.SearchTerm, e.CorrelationId, e.OccurredAtUtc);
}
