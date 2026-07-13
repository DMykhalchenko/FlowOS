# CRM client roster (`/admin/crm`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/crm` — **still a screen** (see *Why the screen has not retired yet*). The «Клієнти» feed cell ships alongside it. |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Crm/ClientListPage.razor` (list + `?id=` inspector — the client card lives here) |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin (until the card moves into a sheet) |
| **Canon** | [`../../me/feed/spec.md`](../../me/feed/spec.md) → «Клієнти» · page-canon §6 |
| **Status** | **half-folded (#2540, epic #2473)** — the **cell ships**; the screen retires once the client card has somewhere else to live. |

## The fold that had to wait for the domain to grow a clock

The retired screen showed **nothing until you typed a search**. To ask who your clients were, you had to already know one — the «Load» smell at its purest: a roster you *interrogate* instead of *read*.

It stayed that way not out of neglect, and this is the part worth keeping on the record. A `Client` carried Id, names, contacts, status, a private note, GDPR flags and a linked actor — and **no time at all**. The only timestamp on the aggregate was `GdprConsentAt`, which is about a *permission*, not about a *relationship*. So:

- **the platform whose entire subject is earned relationships could not say when one had begun**;
- the roster had **no axis to project onto**, so a feed cell over it could only have been an unbounded drum of thousands of rows (the thing this epic forbids) or a cell that shows nothing until you search (the thing it replaces);
- and «Нові учні» had to infer *new* from **other modules' events** rather than read it off the client itself.

#2540 recorded exactly this and concluded — correctly at the time — that `/admin/crm` **could not honestly fold**, and that the real fix was in the domain, not the UI.

`Client.RelationshipStartedAt` (#2542) is that axis. With it the fold is not merely possible but obvious: the cell answers the studio's real question — **who joined, and when**.

## Why the screen has not retired yet — and how that was found

The fold was written end-to-end, the screen replaced by a redirect, and every test stayed green. Then the row was opened **against a live database**, and it went nowhere.

`/admin/crm/{ClientId}` is **not a page**. It is itself a redirect — into `/admin/crm?id={ClientId}`, the **inspector on the list screen**. The client card has never had a home of its own. So retiring the list did not move the card; it **deleted** it, and the shiny new cell led to a door with nothing behind it.

Nothing in the markup, the tests or the canon could have said so. Only running it did — the same lesson as #2520 and #2601, arriving from a third direction.

So this change ships the **cell** and keeps the **screen**, and the fold completes when the card becomes a **sheet** (`CrmClientDetail` already exists as a component — it is what the inspector renders — so the remaining work is the sheet's actions: note, edit, inactivate, membership). Until then the row opens the card that **exists** (`/admin/crm?id=…`). A fold that removes a list must first give the detail somewhere to live; that is the follow-up, and it is not hidden in a comment — it is the reason this spec says *half-folded*.

## Where each capability went

| The retired screen could… | …and now |
|---|---|
| search, then see rows | **the drum** (the cell — the screen's own list stays until the fold completes): who joined, **newest first**, over a **one-year backward window** (§6's date-window law — a span, never an unbounded list, never a «Load» button). A relationship *began*: it is always behind «зараз», so the cell has no forward half. |
| the search box as a **gate** | the feed's own **search**, which filters what is *already on screen* rather than deciding whether anything appears at all. |
| open a client | **unchanged** — the row **navigates** to `/admin/crm/{ClientId}`. The card is a whole surface (memberships, bookings, GDPR, the private note), not a next-move, so it is **not** a sheet (§6b: one detail per feed-item kind — the choice «Сторінки» made in #2510). |
| «New client» | a **group-level trigger** on the cell (`AllowsCreate: true` → `/admin/crm/new`). A roster is the one management list where *add one* is an everyday next-move: a walk-in signs up at the desk. |

## Rows

Essence = the **person**. Context = where the relationship **stands** (active / inactive) — status **marks** the row, it never decides which rows exist. Time = `RelationshipStartedAt`.

A **GDPR-erased** client keeps its row: the relationship existed, and that fact is not erased by erasing the person's data. The name is not this surface's secret to keep — `Client.Erase` already overwrote it in the aggregate — so the row renders that fact as a sentence a human reads («Дані видалено») rather than as the raw `[erased]` placeholder that leaked out of a database.

## Discrepancies / backlog

- **Older relationships are outside the span, not lost.** A studio wanting a client who joined two years ago reaches them through the client card's own routes or search; the cell deliberately does not grow an unbounded tail. If "give me every client ever" turns out to be a real operator question rather than an assumed one, it needs its own answer — recorded here rather than quietly solved with a bigger number.
- **Bulk operations** (the selection-mode toggle the epic sketched) are **not** part of this fold: nothing in the retired screen offered them, and inventing them here would be adding a feature under cover of a refactor.
