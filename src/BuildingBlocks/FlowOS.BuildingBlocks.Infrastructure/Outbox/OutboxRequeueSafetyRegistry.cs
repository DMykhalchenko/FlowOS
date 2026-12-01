// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

// #5987 — the operator-facing answer to "who would this requeue re-invoke, and is that safe". Grouped
// by EventType the same way OutboxDrainer's own constructor already does (kept separate rather than
// shared, because touching OutboxDrainer itself was out of scope for this change).
//
// A DELIBERATELY BOUNDED version of a full "every handler must carry an explicit classification"
// design — see the PR notes for #5987 for the fuller design that was considered and rejected here as
// disproportionate to this task (AGENTS.md: small, vertical, bounded changes).
public sealed class OutboxRequeueSafetyRegistry
{
    private readonly IReadOnlyDictionary<string, IOutboxEventHandler[]> _handlers;

    public OutboxRequeueSafetyRegistry(IEnumerable<IOutboxEventHandler> handlers)
    {
        _handlers = handlers
            .GroupBy(h => h.EventType, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
    }

    /// <summary>The current subscriber type names for <paramref name="eventType"/> — empty when nobody
    /// subscribes.</summary>
    public IReadOnlyList<string> SubscribersFor(string eventType) =>
        _handlers.TryGetValue(eventType, out var subscribers)
            ? subscribers.Select(h => h.GetType().Name).Order(StringComparer.Ordinal).ToArray() // #11449 — by name, not in the order DI registered them
            : [];

    /// <summary>False iff at least one subscriber of <paramref name="eventType"/> carries
    /// <see cref="RequeueUnsafeAttribute"/>. An event type with no subscribers is safe — replaying it
    /// re-invokes nobody.</summary>
    public bool IsSafeToRequeue(string eventType) =>
        !_handlers.TryGetValue(eventType, out var subscribers)
        || subscribers.All(h => !Attribute.IsDefined(h.GetType(), typeof(RequeueUnsafeAttribute)));
}
