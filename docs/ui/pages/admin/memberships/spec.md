# Memberships (`/admin/memberships`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/memberships` — **a redirect, not a screen**. The create/edit forms are unchanged (page-canon §6). |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Memberships/MembershipListPage.razor` (a redirect: `OnInitialized` → `/me/feed?group=memberships`) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — the surface is a **feed cell**, not a page |
| **Canon** | [`../../me/feed/spec.md`](../../me/feed/spec.md) → «Абонементи» · page-canon §6 |
| **Status** | **retired as a screen (#2529, epic #2473)** — the ninth surface folded. |

## What this route is

**Nothing renders here.** The retired screen showed **nothing at all** until you picked a client — the «Load» smell — and then listed that one client's memberships.

## The axis was already in the domain

A membership has a **`ValidUntil`**: a real instant at which it **runs out**. So the cell's time *is* that instant, and it answers the operator's real question — **what is running out, and when**. Still-valid above «зараз», expired below. Nothing had to be invented; the ordinary «зараз» law does the work.

## Where each capability went

| The retired screen could… | …and now |
|---|---|
| show one client's memberships | the **drum** — every membership in the studio, on the expiry axis. |
| **the client picker** | gone. |
| **Suspend** (with a reason code) | a **danger dock key** on `MembershipDetail`, **Active-only** (the domain refuses an already-suspended one), and it asks for the **reason first** — a suspension without a reason is not auditable. |
| **Edit** | a dock key that navigates to the edit **form**. |
| **New membership** | a group-level trigger on the cell. |

## Two defects fixed on the way

- The retired row rendered the **raw status string** (`"Active"`). The cell localizes it.
- Neither the row nor the status could say a membership was **spent**: `RemainingVisits == 0` while still `Active` and in date means it **cannot be used**, and nothing said so. The cell says it.

## Discrepancies / backlog

- Anything else about the memberships surface belongs in [`pages/me/feed/spec.md`](../../me/feed/spec.md).
