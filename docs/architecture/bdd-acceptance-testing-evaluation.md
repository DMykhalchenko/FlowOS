# BDD / Functional Acceptance Testing — Evaluation (#2384)

Trace ID: TRC-TESTING-STRATEGY-001

**Recommendation: DEFER.** Do not adopt a Gherkin/BDD acceptance-testing tier (Reqnroll or
equivalent) now. Revisit only if a concrete new trigger appears (below). This closes the implementation
follow-ups #2389 (implement the framework) and #2390 (CI guard for the tier) as *not-needed-now* — see
[Consequences](#consequences).

## Question

FlowOS's testing tiers (`testing-strategy.md`) are all technical: xUnit domain/application/integration/
architecture, bUnit component, and Playwright E2E (`tests/UI`, `Category=RequiresE2E`). None are
business-readable Given/When/Then scenarios. Is a Cucumber-style functional/acceptance layer worth
adopting? For .NET the idiomatic tool is **Reqnroll** (SpecFlow's actively-maintained successor after
SpecFlow's 2024 sunset) — literal Cucumber is Ruby/JVM/JS-native and does not fit an xUnit/Blazor stack.

## What BDD actually buys, and whether FlowOS needs it

A Gherkin layer has three commonly-cited benefits. Each is assessed against FlowOS as it exists today.

1. **Non-technical stakeholder collaboration** — business analysts / product owners author or read
   `.feature` files in plain language, decoupled from step code. **Not applicable.** FlowOS is built by
   a solo owner plus AI agents; there is no separate non-technical role writing or reviewing acceptance
   criteria. The audience for a scenario is the same person who writes the step definitions. Gherkin's
   central value proposition — the plain-language contract *between* roles — has no second role to serve.

2. **Living documentation** — feature files double as executable spec. **Largely already covered.**
   FlowOS has an unusually strong specification substrate the average repo lacks: `docs/ui/**`
   (`spec.md` + `mockup.html` + component/page **canon** with `§` cross-references), enforced by a
   canon-check gate, plus `docs/domain/*` and `docs/adr/*`. These are the living documentation. A
   parallel `.feature` corpus would duplicate that surface and create a second source of truth to keep
   in sync — the opposite of the canon program's single-source discipline.

3. **A feature-level acceptance narrative the other tiers miss** — the one arguably-real gap. xUnit and
   bUnit are unit/component-scoped; E2E is browser-driven, slow, and `RequiresE2E`-gated (excluded from
   `fast`/`ci`). There is no fast, in-process, feature-level "user does X → system does Y" tier. But
   Gherkin is a heavy way to close it: it adds step-definition indirection, a Reqnroll code-gen build
   step, a new gate category, and a binding-resolution layer — for a narrative an ordinary well-named
   xUnit integration test (`Should_ConfirmBooking_When_SlotHasCapacity`) already expresses without the
   `.feature`↔step plumbing. The naming convention in `testing-strategy.md` (`Should_<X>_When_<Y>`) is
   itself a lightweight BDD phrasing.

## Cost of adopting now

- **Maintenance surface**: `.feature` files + step-definition binding + Reqnroll's generated partials,
  all kept in sync with the app and with the docs/ui canon that already describes the same behaviour.
- **Gate complexity**: a fourth executable tier to categorize across `fast`/`ci`/`RequiresE2E` and wire
  into `dev.ps1` and the daemon pipeline (#2390) — non-trivial for marginal signal.
- **Indirection tax**: step-definition reuse/ambiguity resolution is a well-known BDD maintenance cost;
  it only pays off at a scenario volume and role-separation FlowOS does not have.

## Why DEFER rather than REJECT

The one real gap (a fast feature-level narrative tier) could become worth a dedicated tool if the
project's shape changes. Deferring keeps the door open without paying the cost now. **Reconsider if any
of these triggers appear:**

- A non-technical product/QA collaborator joins who needs to author or sign off acceptance criteria in
  plain language.
- Acceptance criteria start being handed off across a role boundary (e.g. a spec author distinct from
  the implementer) where an executable plain-language contract would reduce miscommunication.
- The E2E suite grows to where a faster in-process acceptance tier is needed AND that tier benefits from
  Gherkin's structure over plain xUnit integration tests.

If none of these hold, the plain-xUnit integration tier + the docs/ui canon remain the better fit.

## Interim: get the feature-level narrative cheaply, without Reqnroll

The lightweight substitute (no new tooling): keep writing feature-level flows as `tests/Integration`
xUnit tests named in the ratified `Should_<Behavior>_When_<Condition>` style, and lean on the docs/ui
canon for the business-readable specification. This gives the acceptance narrative without a parallel
`.feature` corpus or a new gate.

## Consequences

- `testing-strategy.md` records this decision (a "Considered and deferred" note) so it is not
  re-litigated without one of the triggers above.
- **#2389** (implement the BDD framework) and **#2390** (CI guard for the BDD tier) are *deferred*: with
  a DEFER recommendation there is nothing to implement or gate. They should be closed referencing this
  doc, to be reopened only when a trigger fires.
