# FlowGeneralError — spec

| field | value |
|---|---|
| **Type** | `FlowGeneralError` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowGeneralError.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §3 (no fill — tonal only) · §4 (status = dot + text, `--ouchre-ink` warn, no подложка) · §4a (the form / foot-action dock it sits above) |
| **Board** | `canvas/ValidationPhone.html`, `canvas/ValidationDesk.html`, `canvas/ValidationRules.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | built (#7651 — DEC-348 item 5 / D45-V7 / K-6) |

## What it is

**The one general server-error state of a form submit.** When a submit fails for a reason that is **not about a field** — no connection, a 500 — the surface shows a warning-toned plate **directly above the submit keys** carrying the error in plain words, the `TraceId`, and a **«Спробувати ще раз»** retry that re-runs the same submit, idempotent. The human is not at fault (D45-V7), so the tone is a quiet warning, not an alarm.

Distinct from three neighbours:
- **A *field* server error** (a number is taken, a seat is taken) goes **under the field**, not here (D45-V7 first half — that is the field component's job).
- **[`FlowErrorState`](../FlowErrorState/spec.md)** is the **full-surface** recoverable *load* failure (crest icon + serif title + body + Retry that re-runs the surface's load). `FlowGeneralError` is **inline** in a submit flow — the form and its typed values stay on screen (D45-V6); only the submit round-trip failed.
- **A field validation error** (D45-V2) is terracotta `--field-error` under the field; this is the warning `--ouchre` family.

## API

| parameter | type | notes |
|---|---|---|
| `TraceId` | `string?` | The correlation id of the failed request, shown as muted, copyable metadata. When null, no trace line renders. |
| `OnRetry` | `EventCallback` | Re-runs the same submit. The surface must make the retry **idempotent** — a repeated press must not double-submit (D45-V3 busy state). |
| `Message` | `string?` | Override text; defaults to the localized general-error line («Не вдалося надіслати — спробуйте ще раз»). |
| `RetryText` | `string?` | Retry label; defaults to the localized «Спробувати ще раз» (`Common.RetryAgain`). |
| `Busy` | `bool` | `true` while a retry is in flight — the key stays, the text does not vanish, an indicator on the left, `aria-busy`, repeated presses ignored (D41-S5). |

## States

The component **is** the shown error (the surface renders it only when a general submit error exists — there is no hidden/empty state of its own). Renders: warning dot + message → optional `TraceId` line → **«Спробувати ще раз»** key. The key carries the ratified key language: default · hover · focus-visible · press · busy. `role="alert"` so it is announced; focus moves to it on appearance (D41-F7). No animation on the persistent plate.

## Tokens / AA

A tonal warning plate — **no fill, no shadow, no border** (§3): the warning tint `--ouchre-lo` plane, the message and dot in `--ouchre-ink` (the `-ink` twin — `--ouchre` base is only 2.82:1 as text and must not label, token doc #3590), the `TraceId` in `--sumi-3`. Radius as the dock plate. No new yellow token is introduced (D45 «Ответы» item 6).

**Contrast measured (DoD item 2), `--ouchre-ink` on the `--ouchre-lo` warning plane:**

| theme | over `--paper` | over `--paper-1` | AA 4.5:1 |
|---|---|---|---|
| light | 4.61:1 | 4.92:1 | pass |
| dark | 5.93:1 | 5.50:1 | pass |

K-6's "if the warning token fails AA on its background it is reported and decided separately" **does not trigger**: the `-ink` twin clears AA in both themes. (The rejected `--ouchre` base-as-text is 2.82:1 light — not used.)

## Placement

Above the form's submit keys / the foot-action dock (§4a), in the thumb-reachable bottom third on a phone; it pads `env(safe-area-inset-bottom)` via the dock it sits over. The error concerns the action the user just attempted, so it reads immediately before the retry (proximity + convention).

## Discrepancies / backlog

- **Built in #7651; first call site `CreateHallPage` (its generic-exception catch).** The other `EditForm` surfaces are still on their old inline message — wiring them is the follow-up. The field-level server-error half of D45-V7 and the dictionary key → field map (DEC-348 items 2–4) are separate tasks; this component is only the general plate. Wiring it into the remaining `EditForm` surfaces is the follow-up implementation task.
