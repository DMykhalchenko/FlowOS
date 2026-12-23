# ADR-0026: Live Signals Are Data-Free and Carried by an In-Process Broker with a PostgreSQL LISTEN/NOTIFY Backplane

Trace ID: TRC-ADR-0026
Status: Accepted (owner, 2026-10-13)
Related: DEC-263 (the decision record), `docs/ui/redesign/decisions-D22-live-and-push.md` (D22-L1…L6, A2,
Q3, Q4), ADR-0008 (Blazor Server, one `web` container), ADR-0014 (scope isolation in a circuit),
ADR-0015 / `docs/architecture/domain-event-outbox.md` (the transactional outbox), #7242, #7349

## Context

Mechanics of the redesign depend on another person's action in minutes (a request to confirm, a seat
held until a time, a replaced leader). The screen refreshes only on reload. Blazor Server already holds
a SignalR connection per tab (the circuit). The outbox delivers an event only when a handler is
registered, and its drain is periodic (the interval is measured in the Task before the word «live» is
promised).

Production runs **one** `web` container on purpose: a circuit is pinned to the process that opened it.

## Decision

1. **No separate SignalR hub for the UI.** A live update is a server event → a component re-reads
   through the ordinary query (with every access check) → `StateHasChanged`.
2. **A signal carries no data.** `ILiveSignals` is a singleton broker in Web with subscriptions by
   `ActorId` (and by `TenantId` for host screens). An outbox consumer publishes `{kind, refId}`; the
   component re-reads. Rights and GDPR are checked in one place — the query.
3. **The initial kinds** are `ActionItemChanged`, `InboxChanged`, `ConversationMessage`; the set is finalised in the wave.
   `SlotChanged` was listed here and dropped on 2026-12-23 (#8469): nothing published it and no screen listened;
   a class sheet or feed row re-reads on `ActionItemChanged` and by its own refresh. The kind is not persisted
   (it travels by name), so it can be added back in one line when a screen needs it.
4. **Backplane: PostgreSQL LISTEN/NOTIFY.** With one instance the broker is in memory behind the same
   interface; with several, a signal is relayed through `NOTIFY`.
5. **What the backplane does not do.** It makes the *signals* reach a subscriber in another process; it
   does **not** make several replicas possible by itself — a circuit stays pinned to its process, and
   adding a replica is its own piece of work (ADR-0008).
6. **After a reconnect** (#7242) a component re-reads everything; lost signals are not replayed.
7. **A hub for non-Blazor clients** (the `<booking-door>` widget, the future DeveloperPlatform) is not
   built now.

## Consequences

- `ILiveSignals` is a contract in `BuildingBlocks` and an implementation in Web; no module references it.
- The latency of a live update is bounded by the drain interval of `OutboxDrainWorker`; it is measured
  first (DEC-263) and the claim «live» is made only after.
- The retention of an idle circuit (#7242, P2) is a precondition: a signal for a circuit that has been
  dropped is lost by design, and the reload path must be correct.
