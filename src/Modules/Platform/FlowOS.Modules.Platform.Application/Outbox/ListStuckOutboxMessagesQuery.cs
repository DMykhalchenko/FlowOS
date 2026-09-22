// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Outbox;

// #5987 — no parameters: the page reads the whole current queue, no window (spec → "Freshness line").
public sealed record ListStuckOutboxMessagesQuery;

public sealed class ListStuckOutboxMessagesQueryHandler
{
    private readonly IOutboxAdminRepository _repository;

    public ListStuckOutboxMessagesQueryHandler(IOutboxAdminRepository repository) => _repository = repository;

    public Task<IReadOnlyList<StuckOutboxMessageView>> HandleAsync(
        ListStuckOutboxMessagesQuery query, CancellationToken cancellationToken)
        => _repository.ListStuckAsync(cancellationToken);
}
