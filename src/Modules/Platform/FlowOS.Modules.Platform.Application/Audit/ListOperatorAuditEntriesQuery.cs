// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Modules.Platform.Application.Audit;

/// <param name="AsOfUtc">The snapshot a later page is read against, taken from the first page's result. Without
/// it, paging a newest-first log by offset drifts: every load writes its own view entry at the top, so each page
/// turn pushes the previous page's last row onto the next page. Null on a first page — the view entry the read
/// itself writes becomes the snapshot.</param>
public sealed record ListOperatorAuditEntriesQuery(
    OperatorContext Operator, OperatorAuditFilter Filter, int Skip = 0, int Take = ListOperatorAuditEntriesQuery.DefaultPageSize,
    DateTimeOffset? AsOfUtc = null)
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
    DateTimeOffset OccurredAtUtc,
    IReadOnlyList<OperatorAuditFieldChange>? Changes = null);

/// <param name="HasMore">True when rows exist past this page. A truncated list SAYS it is truncated
/// (#5973 DoD): a page that silently ends reads as "that is all of it".</param>
/// <param name="AsOfUtc">Pass this back as <see cref="ListOperatorAuditEntriesQuery.AsOfUtc"/> to read the next page of
/// the SAME list.</param>
public sealed record OperatorAuditPage(IReadOnlyList<OperatorAuditEntryDto> Items, bool HasMore, DateTimeOffset AsOfUtc);

/// <summary>
/// Reads the trail. Viewing it is itself audited (ADR-0022; #5973 DoD) — an operator's interest in another
/// operator's activity is personal-data-adjacent — and the view entry is written BEFORE any row is read, so a
/// failed insert returns no data. Authorization (DEC-138: Support and above) is the caller's, at the door.
/// </summary>
public sealed class ListOperatorAuditEntriesHandler
{
    public const string ViewNotRecorded = "platform.audit.view_not_recorded";

    // The repository's upper bound is exclusive (`<`) and the store keeps MICROseconds while the entry's own instant
    // has 100 ns ticks, so the snapshot's own row needs a microsecond of room to stay inside it. It must stay that
    // small: any wider and a load that follows within the margin has its own view entry counted into the previous
    // snapshot, which is the very shift the snapshot exists to prevent (measured: a 1 ms margin let two in-memory
    // loads collide on CI, one duplicated row). Real loads are a human interaction apart.
    private static readonly TimeSpan SnapshotMargin = TimeSpan.FromTicks(10);

    private readonly IOperatorAuditRepository _repository;

    public ListOperatorAuditEntriesHandler(IOperatorAuditRepository repository) => _repository = repository;

    public async Task<OperatorAuditPage> HandleAsync(ListOperatorAuditEntriesQuery query, CancellationToken cancellationToken)
    {
        var take = Math.Clamp(query.Take, 1, ListOperatorAuditEntriesQuery.MaxPageSize);
        var skip = Math.Max(query.Skip, 0);

        var view = OperatorAuditEntry.RecordOpen(
            query.Operator.Actor, OperatorAuditActions.AuditView, OperatorAuditSubjectKind.AuditLog,
            subjectId: null, subjectStudioId: null, query.Operator.CorrelationId, DateTimeOffset.UtcNow);
        _repository.Add(view);
        try
        {
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Its own key, so the page can say "refused to be read unaudited" rather than "the read failed" —
            // an operator must be able to tell those two apart from an empty log.
            throw new InvalidOperationException(ViewNotRecorded, ex);
        }

        var asOf = query.AsOfUtc ?? view.OccurredAtUtc;
        var bound = asOf + SnapshotMargin;
        var filter = query.Filter with { ToUtc = query.Filter.ToUtc is { } to && to < bound ? to : bound };

        // One row more than asked for: its presence, not a second COUNT query, is what says "there is more".
        var rows = await _repository.ListAsync(filter, skip, take + 1, cancellationToken).ConfigureAwait(false);
        var items = rows.Take(take).Select(ToDto).ToList();
        return new OperatorAuditPage(items, HasMore: rows.Count > take, asOf);
    }

    private static OperatorAuditEntryDto ToDto(OperatorAuditEntry e) => new(
        e.Id, e.ActorId.Value, e.LegacyActor, e.Action, e.SubjectKind, e.SubjectId, e.SubjectStudioId,
        e.Reason, e.SearchTerm, e.CorrelationId, e.OccurredAtUtc, e.Changes);
}
