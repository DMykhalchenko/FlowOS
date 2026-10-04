# Feature-Flag Policy

Trace ID: TRC-PROC-FEATURE-FLAGS-001

## Purpose

State **when** behaviour must sit behind a flag, and the lifecycle a flag follows — so the weekly
release window (`project-management/release-windows.md`) can promote `main` on schedule without ever
choosing between shipping broken behaviour and slipping.

This is the **policy**. The **mechanism** — scopes, the provider rules, `IsProAsync` plan gating — is
`docs/architecture/feature-flags.md` (TRC-FEATURE-FLAGS-001). Policy says *what and when*; architecture
says *how*. The two must not be conflated, and this document does not restate the mechanism.

## The one flag kind this policy governs: the release flag

FlowOS already has runtime gates — but **none of them is a release flag**, and reaching for one of them
to hide unfinished work is a category error:

| Existing gate | Answers | Not a release flag because |
|---|---|---|
| `ExternalCapability` (`IProviderCapabilityRegistry`) | is this provider licensed/configured/active for this **tenant** | it is tenant-scoped provider *licensing*, not a dev toggle |
| `IIntegrationFeatureFlags` / `IPaymentFeatureFlags` | which providers the platform *offers* | a static platform list, flipped by config, not per-change |
| `IProEntitlementQuery.IsProAsync` | is this subscription **paid** | it gates a *finished* capability by plan, not an *unfinished* one by readiness |

A **release flag** answers a fourth question none of those does: *is this user-visible behaviour finished
and verified enough to be seen?* It exists so that incomplete work can be **merged and promoted while
staying dark**, and it is removed once the work is done. This is the kind this policy is about.

> **Mechanism status (as surveyed for #6966, 2026-10-04): the release flag does not exist yet.**
> `Microsoft.FeatureManagement` is named in the architecture doc but is **not wired** — no package
> reference, no `IFeatureManager`, no config section. Building it is **#6980** (blocks the policy being
> fully enforceable). Until #6980 lands, "flag it default-off" is satisfied the only way currently
> available: **do not merge the unfinished user-visible path at all** — keep it on its branch, or split
> the change so only finished, verified behaviour reaches `main`. This note is deleted when #6980 makes
> it false.

## What must be flagged

**Any user-visible behaviour that is merged to `main` before it is complete and staging-verified.**

If a change is whole and verified, it does not need a flag — it simply ships. A flag is for the case
where code must land on `main` (to keep merging continuous and avoid long-lived branches) *before* its
behaviour is ready for a user to meet. The test is **user-visible**: an internal refactor, a new
unused service, a migration that adds a nullable column — none is user-visible and none needs a release
flag. A new page, a new button, a changed flow, a new field a user can see or act on — does, until it is
done.

**Default-off, always.** A release flag is born off and stays off until the behaviour behind it is
complete and verified on staging. A flag that defaults on is not a release flag — it is a merged feature
with an off switch nobody will find.

## Lifecycle

A release flag has exactly three stages, and the third is not optional.

1. **Introduce** — add the flag **default-off**. Record, where the flag is declared: its **owner** (who
   decides when it flips) and a **removal deadline** (a date, not "later"). A flag with no removal date is
   debt with no creditor.
2. **Enable** — flip it on **only when** the behaviour is complete *and* staging-verified with the actual
   action taken (not a screenshot — Definition of Done). The owner flips it. Enabling is a deliberate act,
   not a side effect of merging.
3. **Remove** — once enabled and stable, **delete the flag and the now-dead off-branch** by the recorded
   deadline. The behaviour becomes unconditional. A flag left in after its deadline is a dead mechanism
   that decides nothing (`docs/architecture/feature-flags.md` records the `IsAtLeastAsync` case — a gate
   with no caller is worse than no gate, because it reads as protection).

## Naming

A release flag names the **behaviour** and reads true-when-visible:

```
Release.<Area>.<Behaviour>        e.g. Release.Scheduling.RecurringSlots
```

`Release.` marks it as a temporary release gate — distinct from `ExternalCapability.<Provider>` (the
architecture doc's provider convention) — so a reader and a cleanup sweep can tell a flag that is *meant
to be removed* from one that is permanent. Exact mechanism-level naming is settled by #6980; this is the
policy-level convention it must honour.

## Both states are tested

A flagged path has tests for **both** the on and the off state. Off is not "untested by default": the
whole point is that users meet the off state in production until the flip, so the off state is the one
that must be provably safe. Enabling later must not be the first time the on path runs. Neither state may
rot behind the flag.

## A hotfix never depends on a flag state

A hotfix (`release-windows.md` → *Hotfix lane*) must work **regardless of any release flag being on or
off**. An emergency fix is never gated behind a flag that must first be flipped, and never assumes a flag
has already flipped. If a fix's correctness depends on a flag's position, it is not a hotfix — it is a
feature enable, and it rides a window. This keeps the emergency path free of the one kind of state most
likely to be wrong at 3 a.m.

## References

- `docs/architecture/feature-flags.md` — the mechanism (scopes, `ExternalCapability`, `IsProAsync`), TRC-FEATURE-FLAGS-001
- `project-management/release-windows.md` — why unfinished work must be flag-gated so the window never slips
- `definition-of-done.md` — the flag DoD item and the live-verification requirement enabling relies on
- `#6980` — build the release-flag mechanism this policy depends on
