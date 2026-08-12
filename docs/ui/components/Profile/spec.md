# Profile — spec

| field | value |
|---|---|
| **Type** | `Profile` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Profile.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §5a · [`../../component-canon.md`](../../component-canon.md) §7 (avatar aura) |
| **Vocabulary** | Profile |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | **ratified** (smith) — owner edit-form (§4a) **partly built**: «Про себе» (bio, #2773 — `ProfileBioEditBody`, shown as the first below-hero block) + «Галерея» (#2324, `ProfileGalleryEditBody`) categories live; «Фото» · name/handle · «Дисципліни» remain unbuilt (avatar already has its own inline hero edit; Дисципліни already lives in `/practitioner/settings`) |

The canonical **role-projection surface** — **one** presentational component rendered for **any role** (Учень · Практик · Хост) and either viewing angle (**own** = editable affordances; **peer** = read-only). It **grows with the role**, not a separate page per role. Shared by `/me/profile` (student variant) and `/practitioner/profile` (own-mode).

## API (key)

| Parameter | Type | Purpose |
|---|---|---|
| `DisplayName` (req) · `RoleLabel` · `Disciplines` · `PrimaryElement` | string | Identity + element tint (`wood/fire/earth/metal/water`). |
| `AvatarRef` | string? | Photo; else initial. |
| `MetaPrimary` (`· `-joined) · `MetaSecondary` | list/string | Location · practice-time · counts; second line (e.g. «відвідано N занять»). |
| *(retired #2131)* | — | The former per-role action row (`Actions` / `FlowPlate`) is **removed** — the profile is identity + a role-scoped event list, not an action surface. Below the hero: role content → the role's event list via [`ProfileEventRow`](../ProfileEventRow/spec.md). |
| `ShowGallery` · `GalleryRefs` | bool/list | Horizontal `Gallery` drum — **practitioner & host only** (a student carries no gallery). |
| `DefaultGalleryRef` | string? | #3310 — the photo the practitioner designated as their default; the drum **opens centred on it** (forwarded to `Gallery.FocusRef`), and falls back to the middle tile when null. Read-only here: designating happens in the §4a drum's Галерея category. |
| `GalleryEditHref` · `GalleryEditLabel` | string? | Own-mode only (#2324): link into the §4a drum's Галерея category. `null` = no edit affordance (peer view). |
| `OwnEditable` · `Location` · `OnAvatarSelected` · `EditHref` | — | Own-mode: **avatar upload is the only hero-inline edit affordance** (#2823); the city is **not** shown a second time anywhere in the hero — it already reads on the `MetaPrimary` (pf-meta) line above, same as every other viewing angle (#3654) — and everything editable — bio, location, gallery — is edited via a **single «Редагувати» button** (`EditHref` → `/practitioner/profile/edit`, the §4a drum). The old per-field inline location editor (`OnLocationSaved`) and «Edit gallery» link were retired by #2823. |
| `Bio` | string? | The practitioner's «Про себе» text (#2773), rendered read-only as the first below-hero block. Absent (no empty box) when unset. Editing is NOT inline — it lives on the `/practitioner/profile/edit` «Про себе» category. |

## Behaviour (§5a / §7)

- **Identity hero:** a **nebula aura** that **fills the hero as an ambient background** (the person's discipline colours, wispy clouds running its full height — §7 profile hero variant) — **not** a small clipped blob behind the avatar. It sits behind a **frosted avatar** (the ratified **thin ring + discipline-light aura**, no nebula) + name + role + disciplines + meta. **#2812 (owner ruling 2026-07-15): the hero avatar is a LARGE-core variant** — the photo fills the avatar circle (`FlowAvatar CorePortion="0.85"`, `Size="140"`) and the discipline aura recedes to an edge halo, rather than the default small-core-in-a-nebula (§7) used everywhere else. This is profile-hero-only; the shared `FlowAvatar` default (`CorePortion=0.30`) is unchanged. **This `Size="140"`/`CorePortion="0.85"` pair is the profile-hero identity, not a Profile-component-only detail — any other identity-hero surface (`PractitionerPublicProfilePage`'s public `/p/{slug}` hero) uses the same pair, so the same person reads at the same visual weight on both (#3947 — before this, the public hero independently hardcoded `Size="96"`, a 46% smaller avatar with no shared token).**
- **Discipline line is contained, not unbounded (#3947).** `.pf-discs` clamps to **2 lines with an ellipsis** (`max-width: 320px`, `-webkit-line-clamp: 2`) — a long discipline list (observed: ~35) no longer wraps into a multi-line wall of dot-separated text.
- **The cloud spans the VIEWPORT, not the content column (#2490, smith 2026-07-12).** Breaking out of the page's padding is not enough — the profile's content column is centred and capped, so a cloud sized to it reads as a **tinted panel** with two vertical edges down the middle of the screen. The nebula is full-bleed to the window (`100vw`), and **all three open edges dissolve**: left and right fade out exactly as the bottom already did. **No hard edge anywhere** — an ambient field has no boundary you can point at; the moment you can see where it stops, it has stopped being ambient and become a box.
- **Grows per role (ratified #2131 — no button row):** student = hero + minimal meta + «Останні заняття» (completed events, teacher-focus), **no gallery**; teacher = + «про себе» text + `Gallery` drum + «Де викладала» (studio-focus); host = + halls (name · capacity) + «Заняття у студії» (teacher-focus). The role-scoped event lists render via [`ProfileEventRow`](../ProfileEventRow/spec.md). Same component, more surfaces unlocked.
- **Below-hero order:** teacher/host = «про себе» → (host: halls) → `Gallery` drum → the role's event list; student = «Останні заняття» directly (no gallery). Each list owns its empty/loading state.
- **Own vs peer:** peer → read-only. **Own → an edit FORM available to the owner** (page-canon §5a): the profile's editable fields open in the **§4a editing surface** — a category **drum** (Фото · Основне · Дисципліни · Галерея) with the **contextual dock** (Закрити · Guide · Зберегти, Зберегти = take accent). The hero's inline avatar is a quick-edit and the city reads once, on the pf-meta line, exactly as it does for a peer viewing the same profile (#3654 — a duplicate standalone city line here was removed); a **single «Редагувати» button** (#2823) opens the full **edit form** — the structured owner surface for name/handle, disciplines, bio, location, and gallery. (Per-field inline editors on the view were retired by #2823 — «one Edit», not scattered affordances.) (Deep account config still lives in settings — the edit form is profile-scoped.) **Built so far:** the **Основне** category (bio #2773 + city/location **#2823** — the two merged into one «Основне» body, per this drum's definition) and **Галерея** (#2324), at `/practitioner/profile/edit` (`SettingsShell` reused as-is — §4a is one canonical pattern, not settings-only despite the shared component's historical naming). Its dock has no batch commit (each upload/remove already persists immediately), so «Зберегти» is relabelled "Done"/«Готово» and always enabled — it just closes back to the profile, same as «Закрити». **Фото**/**Основне**/**Дисципліни** remain unbuilt — avatar editing already lives inline on the hero (`OnAvatarSelected`), and Дисципліни already lives in `/practitioner/settings`, so their place (if any) inside this drum is an open question for whoever picks up the rest of §4a, not decided here.
- **Own-mode gallery, empty state (#2324):** the gallery section stays reachable in own-mode even at zero photos (`GalleryEditHref` renders an edit-entry link) — otherwise there would be no way to ever add the first photo from Profile itself. A peer keeps the original behaviour: an empty gallery renders nothing.
- **Довіра is never rendered here; there are no reviews** (trust is direction, never a number — §5a/§8a).

## Composition

- **Composes:** the ratified avatar (thin ring + aura), `Gallery` (horizontal drum), [`ProfileEventRow`](../ProfileEventRow/spec.md) (role-scoped event lists), `FlowLineField`-style inline location edit. *(The `FlowPlate` action row is retired — #2131.)*
- **Composed by:** `/me/profile`, `/practitioner/profile`; the `Профіль` facet home (grows per role).

## Discrepancies / backlog

- ~~**Hero avatar — verify no leftover nebula geometry.** (#1884/#1886)~~ **RETRACTED** — there is no leftover nebula on the avatar to remove: the hero renders a plain (non-`Ambient`) `FlowAvatar` (`src/Web/FlowOS.Web/Components/Shared/Profile.razor:166`), and the nebula is a *separate* full-bleed ambient layer (`.pf-nebula`, `Profile.razor.css:34-46`) — by design (see Behaviour), not avatar geometry. *(This retracts only the "leftover geometry" half; whether `FlowAvatar` actually renders §7's promised thin 1px ring + frosted backing is a live question recorded in [`FlowAvatar`](../FlowAvatar/spec.md), not settled here.)* (canon-rot sweep #2460)
- ~~**Confirm the nebula uses discipline-colour tokens; keep trust off the surface.** (#1886)~~ **CONFIRMED — closed as verified.** The nebula is the real discipline blend, driven by `ProfileHeroDto.AuraWeights` (#2063) → `Profile.razor:15,113` → the element-tint custom properties in `Profile.razor.css:63-67`; trust is rendered nowhere on this surface. (canon-rot sweep #2460)
