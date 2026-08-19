# CrmClientDetail — spec (folded)

| field | value |
|---|---|
| **Type** | `CrmClientDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/CrmClientDetail.razor` |
| **Status** | **folded** → see [`FlowFeedItem`](../FlowFeedItem/spec.md) |

CRM projection expanded (detail = same item expanded, §6).

This component is **not a separate blueprint** — its behaviour is documented under **[FlowFeedItem](../FlowFeedItem/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

## Action row — the primary action glows on BOTH halves (#4206)

The primary action key (`.cc-ak-prim`) is marked by colour, not weight (control-language variant C), and the mark is a take-glow carried by **both** of its children: `text-shadow` on the label and `filter: drop-shadow(...)` on the icon. Half of it is not a variant — a glowing label beside a flat icon reads as a rendering fault, which is exactly how it shipped: the icon rule was written `.cc-ak-prim :global(svg)`, and `:global()` is a CSS-Modules construct Blazor copies into the bundle verbatim, so no browser ever parsed it while the label rule beside it worked. Recorded spec-first at #4206 (owner ruling) when stylelint surfaced it. The Blazor mechanism for reaching a child component's markup — the icon comes from `<FlowIcon>`, which carries its own scope id — is `::deep`.

## Content rule — memberships (#3802)

The *frame* stays FlowFeedItem's (§6, Контекст/Суть/Подробиці). This section records only what the frame cannot: **how many** membership rows the detail shows, and **which** one it marks. Written spec-first here because `flowos canon CrmClientDetail` resolves to this file, so it is where the next reader looks.

A client may legitimately hold **several** memberships at one studio at the same time — the `(TenantId, ClientId)` index is deliberately not unique (owner ruling on #3642). Therefore:

- **Every currently-valid membership is its own row**, with its own remaining-visit count and expiry. Never collapsed to one, never summed into a combined total — the same rule `/me/profile` follows for the client's own view (#3744).
- **The row a booking would actually draw from is marked**, and "actually" is not a guess: it is whichever `GetUsableMembershipQuery` selects — earliest `ValidUntil` first (owner ruling 2026-07-20), tie-broken by earliest `PurchasedAt` (#3744). The card orders rows the same way, so the marked row is first.
- **Validity is asked of the domain, not inferred from the status string.** A membership can read `Active` and still be unusable today (outside its window, or exhausted); `Membership.IsValidOn` is the only authority. A card that filters on `Status == "Active"` shows an operator an entitlement the booking path will refuse.
- When the client holds none that are valid, the region says so rather than disappearing — "no membership" is an answer the operator needs (the client pays per class), not an absence.

**What this replaced, and why it mattered:** the card sorted `OrderByDescending(m => m.ValidUntil)` and rendered a single row — so it showed the **latest**-expiring membership while consumption draws the **soonest**-expiring. The operator and the booking path disagreed about which membership was in play, and any second membership was invisible entirely (#3802).
