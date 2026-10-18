# ADR-0019: A Payment Provider Connection Belongs to a Subject, Not to a Tenant

Trace ID: TRC-PATTERN-PAYMENT-001
Status: Accepted (owner ruling, 2026-08-27)
Related: DEC-094 (hoteling), DEC-095, DEC-011 (only its InstructorAssignment part is DEC-031's) (PractitionerProfile is platform-scoped),
ADR-0002 (shared PostgreSQL with TenantId isolation), ADR-0017 (order and settlement ledger)

## Context

DEC-094 rule 1 says the owner of the event takes the payment, and rule 6 says each event owner
connects their OWN provider — "which is already how credentials are held". Measured 2026-08-27,
that last clause was not true:

- `PaymentProviderConnection` is `ITenantOwned` with a **non-nullable** `TenantId`, and
  `Connect()` requires one.
- The repository keys every read by tenant (`Where(c => c.TenantId == tenantId)`), and the Web
  client's only entry point is `GetConnectionsAsync(Guid tenantId)`.
- `PaymentsSettingsBody.razor` returned early when the viewer had no tenant claim, leaving an
  independent practitioner with a permanently **locked** payments screen: the provider rows still
  rendered, but no connection was ever loaded and the entitlement was never read, so every rail showed
  the «Розблокувати Pro» lock — to a person who may well be paying for Pro. (An earlier draft of this
  line said the page rendered *nothing at all*; review measured it and it does not — `_providers` and
  `_rows` are populated before the early return. The narrower claim is the true one, and it is the one
  a reader should be able to trust in an ADR.)

So a practitioner-owned connection could not be represented, stored, or read. Two consequences land
on exactly the audience DEC-094 names as primary: one human who is both practitioner and studio
owner needs two subscriptions, and a paying practitioner teaching at a studio they do not own cannot
take an online payment — which under hoteling is their ordinary working day.

This also blocked #4544: routing a booking's money to the event owner has nothing to route to while
the owner is a practitioner.

## Decision

**A payment provider connection is owned by a SUBJECT — a studio (its `TenantId`) or a practitioner
(their `PlatformActorId`) — and not by a tenant.** `PaymentProviderConnection` carries a
`ConnectionOwner(Kind, Id)` and no longer implements `ITenantOwned`.

The pair is opaque, never a foreign key: a practitioner is a platform actor with no tenant (DEC-011),
so a Payments row cannot hold an FK to one without joining across a context boundary.

## Why this shape rather than a second aggregate

The alternative considered and rejected was a sibling `PractitionerPaymentConnection : IPlatformOwned`
alongside the tenant-owned one. It touches no invariant and moves no live credential, but it
duplicates the credential, verification and rail logic, and — the deciding cost — **every read path
would have to ask both aggregates**, creating a new defect class of "asked only one". A payment rail
that is silently absent because the caller queried the wrong table is the same failure this ADR
exists to remove, reintroduced one layer up.

The chosen shape is not novel in this repository. `Platform.Domain.Subscriptions.Subscription` is
already **not** `ITenantOwned`: it carries a `SubscriptionSubject(Kind, Id)` and serves a studio or a
practitioner through one aggregate. That is the very aggregate DEC-094 rule 7 pairs with this one —
the entitlement gate reads the event owner's subscription, and the money goes to the event owner's
connection. Having the two answer "who is this" in different shapes is what made rule 7 hard to state
in code at all.

## Consequences

- **`AGENTS.md`'s "every entity and aggregate must implement `ITenantOwned`" gains a second recorded
  exception**, after DEC-011's `PractitionerProfile`. The rule is amended in place rather than left
  standing and quietly violated — a hard invariant with undocumented exceptions is not an invariant.
  `Subscription` was already a third, undocumented one; this ADR names it.
- **Isolation is unchanged in mechanism.** There was never a global query filter on this entity —
  isolation was always an explicit `Where` predicate — so the predicate changes from tenant to owner
  and nothing about the enforcement model moves. The unique index becomes
  `(owner_kind, owner_id, provider)`, preserving one-connection-per-(owner, provider).
- **Outbox rows for this aggregate's events carry a null tenant.** `DomainEventOutboxInterceptor`
  stamps the tenant from `ITenantOwned`; a non-tenant aggregate yields null, and the column is
  nullable. `Subscription`'s events already behave this way, so this is the existing convention, not
  a new hole. The events themselves carry the `ConnectionOwner`, which is the fact a consumer needs.
- **`TenantScopeGuard` no longer applies to this aggregate, and that is a real loss of a layer.** The
  guard takes an `ITenantOwned`, so the two `TenantScopeGuard` tests that guarded these rows could not
  be ported — the boundary moved. Deleting them silently would have dropped a defence while every
  other test stayed green, so they are replaced by tests of what actually protects the rows now: the
  repository's owner predicate and the unique index, exercised against a real database. The sharpest
  case only exists under the new model and is tested explicitly — **a `TenantId` and a
  `PlatformActorId` are both Guids sharing one column**, so a predicate that compared the value and
  ignored the `Kind` would hand one subject the other's credentials, and nothing in the type system
  catches that once they share storage.
- **Credential encryption is rekeyed, and the studio purpose string is FROZEN.** A DataProtection
  purpose participates in key derivation, so changing it makes every credential stored under the old
  one undecryptable — with no deploy-time error, the first symptom being a live rail throwing on its
  next charge and the plaintext unrecoverable. `ConnectionOwnerKind.Studio` therefore keeps the exact
  pre-#4545 string and only `Practitioner` gets a new namespace;
  `CredentialPurposeCompatibilityTests` pins this by decrypting a ciphertext produced under the
  literal old purpose, and would fail if anyone ever collapsed the two branches into one
  interpolation. The same freeze is what keeps already-saved payer cards
  (`SaveStoredPaymentMethodCommand`, which borrows this service) readable.
- **The migration renames rather than adds.** Every existing row is studio-owned — that is the
  correct value and it is written explicitly, not defaulted.
- **#4544 unblocks**: a booking can resolve the owner's connection once the owner can hold one.

## What this ADR does NOT decide

Whether a practitioner may hold a connection while inside a tenant they do not own is a
**permission** question, answered by the entitlement gate and by #4548's temporary host grant — not
by the ownership shape. This ADR only makes the owner expressible.
