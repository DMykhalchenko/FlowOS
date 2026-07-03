# Profile — spec

| field | value |
|---|---|
| **Type** | `Profile` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Profile.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §5a · [`../../component-canon.md`](../../component-canon.md) §7 (avatar aura) |
| **Vocabulary** | Profile |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | **ratified** (smith) — incl. owner edit-form (§4a) |

The canonical **role-projection surface** — **one** presentational component rendered for **any role** (Учень · Практик · Хост) and either viewing angle (**own** = editable affordances; **peer** = read-only). It **grows with the role**, not a separate page per role. Shared by `/me/profile` (student variant) and `/practitioner/profile` (own-mode).

## API (key)

| Parameter | Type | Purpose |
|---|---|---|
| `DisplayName` (req) · `RoleLabel` · `Disciplines` · `PrimaryElement` | string | Identity + element tint (`wood/fire/earth/metal/water`). |
| `AvatarRef` | string? | Photo; else initial. |
| `MetaPrimary` (`· `-joined) · `MetaSecondary` | list/string | Location · practice-time · counts; second line (e.g. «відвідано N занять»). |
| `Actions` · `ActionsAriaLabel` | RenderFragment | Role actions as **`FlowPlate` children** — never full-width (§4). |
| `ShowGallery` · `GalleryRefs` | bool/list | Horizontal `Gallery` drum — **practitioner & host only** (a student carries no gallery). |
| `OwnEditable` · `Location` · `OnAvatarSelected` · `OnLocationSaved` | — | Own-mode: avatar upload + inline location edit — **the only edit affordances** (structured config lives in settings). |

## Behaviour (§5a / §7)

- **Identity hero:** a **nebula aura** that **fills the hero as an ambient background** (the person's discipline colours, wispy clouds bleeding past the hero sides and running its full height — §7 profile hero variant) — **not** a small clipped blob behind the avatar. The clouds fade to transparent so the hero's `overflow:hidden` clip lands on transparent pixels (no hard edge). It sits behind a **frosted avatar** (the ratified **thin ring + discipline-light aura**, no nebula) + name + role + disciplines + meta.
- **Grows per role:** student = hero + minimal meta, **no gallery, no creator actions**; practitioner/host = + `Gallery` drum + role-action `FlowPlate`. Same component, more surfaces unlocked.
- **Actions** grouped on a `FlowPlate` → menu (never a stack of full-width buttons); primary = take colour only (accent C).
- **Own vs peer:** peer → read-only. **Own → an edit FORM available to the owner** (page-canon §5a): the profile's editable fields open in the **§4a editing surface** — a category **drum** (Фото · Основне · Дисципліни · Галерея) with the **contextual dock** (Закрити · Guide · Зберегти, Зберегти = take accent). The hero's inline avatar + location are quick-edits; the full **edit form** is the structured owner surface for name/handle, disciplines, bio, location, and gallery. (Deep account config still lives in settings — the edit form is profile-scoped.)
- **Довіра is never rendered here; there are no reviews** (trust is direction, never a number — §5a/§8a).

## Composition

- **Composes:** the ratified avatar (thin ring + aura), `FlowPlate` (actions), `Gallery` (horizontal drum), `FlowLineField`-style inline location edit.
- **Composed by:** `/me/profile`, `/practitioner/profile`; the `Профіль` facet home (grows per role).

## Discrepancies / backlog

- Hero avatar must use the ratified §7 treatment (thin ring + discipline aura) — verify no leftover nebula geometry. (#1884/#1886)
- Confirm the nebula uses discipline-colour tokens; keep trust off the surface (blocked-adjacent to the M6 TrustLedger work). (#1886)
