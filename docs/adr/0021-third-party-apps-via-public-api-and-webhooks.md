# ADR-0021: Third-Party Apps Run Outside the Process — Public API + Webhooks (Model A)

Trace ID: TRC-ADR-0021
Status: Accepted
Related: #5032 (parent epic — DeveloperPlatform module), DEC-114 (`DeveloperAccount`/`AppRegistration`
are `IPlatformOwned`), `docs/architecture/extensibility.md` (Provider Registry Model, generalized
outward here), `docs/architecture/capability-catalog-and-extensions.md` (the no-dynamic/untrusted-
plugin-loading invariant this ADR preserves rather than amends), AGENTS.md → *Forbidden Without
Explicit Approval* (microservices), DEC-094 rule 6 (merchant-of-record posture)

## Context

#5032 scopes a `DeveloperPlatform` module: third-party developers building integrations against a
studio's scheduling, booking, membership, operational-attendance, tiered client data, and non-payment
shop/leasing data, through a per-tenant install/consent flow. Before any aggregate is designed, the
epic needs one settled question: where does third-party code run?

FlowOS already has a provider-based extensibility mechanism (`extensibility.md`): payment providers,
notification channels, storage providers, social/integration providers are all in-tree adapters,
reviewed and shipped by FlowOS itself, executing in-process. `capability-catalog-and-extensions.md`
states plainly that this is deliberate — "No dynamic/untrusted plugin loading" — because every
provider today is FlowOS's own code.

A third-party developer is not FlowOS's own code. Generalizing the Provider Registry pattern outward
to external developers, as #5032 asks for, means answering whether that invariant bends, and if not,
what shape replaces "the provider is in-tree."

## Decision

**Model A: third-party apps run entirely outside the FlowOS process. The only contract is a public
API (reads/writes against the epic's in-scope domain surface) plus outbound webhooks for the epic's
in-scope domain events, gated by per-tenant OAuth-style install/consent and a closed, versioned
`AppScopeSet`.**

This does not amend `capability-catalog-and-extensions.md`'s "no dynamic/untrusted plugin loading"
line — it satisfies it by construction. No third-party code is ever loaded, compiled, sandboxed, or
executed by FlowOS. The trust boundary is the network edge (a scoped, revocable API token in; a
signed, SSRF-guarded webhook out), not a runtime isolation mechanism. The Provider Registry Model is
generalized in shape (a catalog of pluggable external parties, per-tenant configuration state) but not
in trust level: internal providers stay in-tree and FlowOS-reviewed; third-party apps stay fully
out-of-process. The two are related patterns, not one mechanism, and a future author should not
conflate "add a payment provider" with "onboard a third-party app" — they cross different trust
boundaries even though both are catalog entries.

## Considered Options

**(A) Public API + webhooks — chosen.** Apps run entirely outside the FlowOS process/host. Real
self-service (no FlowOS review cycle gates an install), and no new runtime-isolation engineering is
needed because there is no third-party runtime to isolate — the existing outbox/webhook delivery
mechanism (ADR-0015) generalizes to an external subscriber.

**(B) Vendor-source-merge — rejected.** Reviewed third-party source merged into the FlowOS binary,
the same shape as today's internal providers. Not self-service: every integration needs a FlowOS-side
review, merge, and deploy before it can run, which does not scale to an open developer ecosystem and
keeps FlowOS on the hook for reviewing code it did not write. It also collapses the trust boundary
this ADR exists to draw — a bug or a malicious line in vendor-merged code is a FlowOS incident,
indistinguishable in blast radius from FlowOS's own defects, exactly the failure mode
`capability-catalog-and-extensions.md`'s no-untrusted-loading line is there to prevent.

**(C) Sandboxed/isolated runtime plugins (WASM or an isolated microservice per app) — rejected.** Real
self-service, and would keep third-party code closer to FlowOS's own data model than an API round-trip
does. Rejected on three independent grounds, any one of which is sufficient:

1. **It is a multi-quarter build in its own right** — a capability-scoped WASM host or a per-app
   isolated process, with its own resource/time-limiting and its own failure modes, is a standalone
   engineering project, not a side effect of shipping #5032's four aggregates.
2. **An isolated-microservice-per-app shape is presently a forbidden architecture.** AGENTS.md →
   *Forbidden Without Explicit Approval* lists microservices as not to be added without explicit
   approval; running third-party code as one isolated service per installed app is exactly that,
   multiplied per app. Building it would need that approval ratified first — this ADR does not grant
   it, and treats the option as closed until someone does.
3. **Even the WASM variant still executes untrusted code host-adjacent**, which is the same line
   `capability-catalog-and-extensions.md` draws against today — sandboxing changes the blast radius of
   a compromise, it does not change that FlowOS would be running someone else's code at all. Model A's
   "no execution, ever" property is strictly stronger and costs nothing extra given #5032's scope
   (workflow-automation surface, not low-latency in-process compute).

## Consequences

- **The epic's four aggregates are a direct consequence of this decision, not an independent design
  choice.** `TenantAppInstallation` and `WebhookDelivery` (DEC-114) exist because Model A's trust
  boundary is enforced by per-(tenant,app) scoped tokens and signed, retried webhook delivery — there
  is nothing analogous to install or deliver under Model B (the app just runs), and Model C would need
  a runtime-isolation aggregate this ADR does not introduce.
- **Security posture rests on scope + network boundary, not code isolation.** SSRF-guarding on
  developer-supplied webhook URLs, delivery-time re-authorization, and per-(tenant,app) rate limiting
  (all epic acceptance criteria) exist precisely because the boundary is the network edge; there is no
  sandboxed-runtime NFR to design because there is no third-party runtime.
- **Payments, the Trust ledger, and pedagogy content stay unreachable by construction, not by a
  runtime check.** No third-party code executes in a process that could reach `Payments`, `TrustLedger`,
  or `ContentHub` — the only path in is whatever `AppScopeSet` explicitly grants, and the epic grants
  none of those scopes (DEC-094 rule 6's merchant-of-record posture for Payments; the epic's own
  out-of-scope list for the rest).
- **Model B and Model C remain available as future escalation paths, not as this epic's fallback.** If
  a future integration class genuinely needs in-process access Model A cannot express, adopting either
  needs its own ADR. Model C specifically needs a ratified Forbidden-Without-Approval exception for
  microservices before any implementation work — this ADR names it as the rejected alternative, it does
  not pre-clear it.
- **`extensibility.md` and `capability-catalog-and-extensions.md` are unchanged.** This ADR generalizes
  their pattern outward for a new, external-trust-level catalog entry; it does not edit either
  document's stated invariants, because Model A does not violate them.

## Rollback / Revisit Criteria

- Revisit if a real developer partner needs an integration class the public API + webhook surface
  cannot express adequately in production (e.g. true sub-second bidirectional sync) and the available
  mitigations — polling, batched/higher-frequency webhooks — prove insufficient.
- Revisit if per-tenant install volume outgrows what a per-(tenant,app) rate-limited API + webhook
  model can sustain.
- Reopening Model C requires ratifying a microservices/sandboxed-runtime exception under AGENTS.md's
  *Forbidden Without Explicit Approval* first; this ADR does not itself constitute that approval.
- **Not** a revisit trigger: adding more domain events or `AppScopeSet` entries to the API + webhook
  surface. That is ordinary epic scope growth under Model A, not a reason to reconsider the model.

## Related Documents

- #5032 — parent epic, DeveloperPlatform module (API + webhooks)
- DEC-114 — `DeveloperAccount`/`AppRegistration` ratified `IPlatformOwned`, downstream of this decision
- DEC-094 rule 6 — merchant-of-record posture; why no payment scope reaches a third-party app
- `docs/architecture/extensibility.md` — Provider Registry Model, generalized outward here
- `docs/architecture/capability-catalog-and-extensions.md` — states the no-untrusted-loading invariant
  this ADR preserves
- AGENTS.md → *Forbidden Without Explicit Approval* — why Model C is rejected as currently scoped
- `docs/architecture/domain/developer-platform-blueprint.md` — epic child #3, #5037/PR #5177; cites
  this ADR rather than restating it
