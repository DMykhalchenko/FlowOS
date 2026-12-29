# SocialLinks — spec

| field | value |
|---|---|
| **Type** | `SocialLinks` (+ the pure `SocialLinkInput` validator it delegates to) |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/SocialLinks.razor` (+ `.razor.css`), `src/Web/FlowOS.Web/Settings/SocialLinkInput.cs`, `wwwroot/js/social-links.js` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 (line field), §3b/`FlowKeyRow` (key law), §1 (44px target) · [`../../page-canon.md`](../../page-canon.md) §5a/§5b (settings row-law) |
| **Vocabulary** | Соцмережі · Посилання |
| **Board** | `canvas/PublicProfile.html`, `canvas/DeskPublic.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done (#7051, epic #6941) — **net-new**; no canon existed for it, so this file is the canon. Consumers: `PersonalInfoSettingsBody` and `StudioSettingsBody`, both swapped onto it by this change (the architecture dead-component guard, #2469, forbids a shared component with no call site, so «built, wired later» was not an option) |

One component for **both** profiles' «Соцмережі», replacing two hand-rolled editors that had drifted apart (`PersonalInfoSettingsBody`: seven stacked `FlowLineField`s with a group hint; `StudioSettingsBody`: seven fields under a group head + intro). Both rendered the same seven rows through different markup and different error placement.

## What it is

A run of **brand keys** — one per `SocialNetwork`, in the enum's own declaration order (the canon render order every projection already iterates) — and, under it, the **editor of the one key that is open**. A key carries the network's glyph (`FlowIcon`, the monochrome silhouettes the public pages already use) over its caption; a network that holds a link is marked set (take tone), an empty one is quiet.

**«Брендовані» means the brand's own glyph and name, not its colour.** The public pages' visual law admits no element colour outside the mastery map (`docs/ui/pages/p/[slug]/spec.md` → Соцмережі), and `FlowIcon` says in its own source that its marks are deliberate monochrome silhouettes that must not be swapped for official assets. This editor speaks the same language as the page it feeds. *(Reading of the issue text — flagged as an open question in the PR.)*

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Links` | `IReadOnlyDictionary<SocialNetwork, string?>` | — (**EditorRequired**) | Stored absolute URL per network; a missing / blank entry is «not set». |
| `OnChanged` | `EventCallback<SocialLinkChange>` | — (**EditorRequired**) | Raised **only with a value that already passed validation**: `(Network, Url)` for a set/replace, `(Network, null)` for a clear. Persisting is the parent's job. |
| `Loading` | `bool` | `false` | Skeleton keys, editor disabled. |
| `Disabled` | `bool` | `false` | Keys stay readable, editing and clearing are off (a parent mid-save). |
| `NamePrefix` | `string` | `"social"` | `Name` of each field is `{NamePrefix}-{network}` (`practitioner-social-instagram`, `studio-social-instagram` stay stable for the parents' tests). |

The component owns **no persistence and no tenant/actor knowledge**: the personal profile commits through `IPractitionerClient.SetSocialLinksAsync` (the whole merged set), the studio through `IStudioSettingsClient.SetSocialLinkAsync` (one network) — both fold under `OnChanged`. **A write the parent's backend refuses** (a value `SocialLinks` let through can still fail — a persistence error, a rule the domain adds later) is the parent's to show: it restores the previous value into `Links`, sets its own group-level error, and the component's field re-keys to the stored value. Neither parent keeps a per-row error any more — a *format* error never reaches them.

## Validation — before the callback, per network

The single source of truth is the domain: `SocialLink.TryCreate(network, input)` (BuildingBlocks). `SocialLinkInput.Validate` is a thin, pure adapter over it that returns `Empty | Valid(normalizedUrl) | Invalid`, so the component never re-implements a rule it could drift from. What the domain rules mean in the editor:

| Network | A handle (`@maria`, `maria`) | A URL | Rejected before save |
|---|---|---|---|
| Instagram · Telegram · Facebook · TikTok · YouTube | → canonical profile URL (`https://instagram.com/maria`) | on the network's **own host** → collapsed to the same canonical form (`www.instagram.com/maria/` ≡ `@maria`); a multi-segment URL on its host is kept as typed | a URL on **another host** (the row says Instagram and would open something else), a non-`http(s)` scheme, a handle with characters outside `A–Z a–z 0–9 . _ -` or longer than 64 |
| Viber · Сайт | not accepted (no handle namespace) | any absolute `http(s)` URL | a bare handle, a non-`http(s)` scheme |
| any | — | — | whitespace-only input is **Empty**, never Invalid |

**Empty** commits a clear (`OnChanged(network, null)`) — blanking a field removes the link, the same posture both old editors took. **Invalid** commits nothing: the row shows an inline error under the field (`ProfileSocialEdit.Invalid`, «{network}»), the stored value is untouched, and **no other network's edit is blocked or lost** (the old personal editor held *every* write while any row was invalid because it sent the whole set; the component raises one network at a time and the personal consumer merges the set itself).

## Paste

A pasted value is trimmed before it is validated; a pasted full URL or `@handle` resolves exactly as typed. After a **valid** commit the field shows the **canonical full URL** (not the handle the person typed) — the person sees what the public page will link to, and it is what the copy action copies. There is no separate «Вставити» button: the field *is* the paste target, on every device (a clipboard-read button would need a permission prompt and would still need a field).

## Copy

A set network's editor row carries a trailing **copy** key (`FlowIcon link` — the repo has no `copy` glyph and this change does not add one — ≥ 44 × 44 px hit area). Click → `navigator.clipboard.writeText(url)` via `social-links.js` (`copyText`; the same module moves focus to the opened field); the glyph becomes `check` for ~2 s and a polite live region says «Скопійовано» — the same just-copied idiom `/p/{slug}`'s share key uses. A browser without the Clipboard API shows nothing and logs nothing wrong: the full URL is already selectable in the field, which is the fallback. Copy never appears on an empty network.

## Behaviour

- **One key open at a time.** Tapping a key opens its editor (focus moves to the field); tapping it again, or another key, closes/switches. Nothing is open on arrival, unless the host names a network (`OpenOnArrival`: the visibility checklist's «Контакт у «Зв'язок»» opens Telegram and brings the field into view) — a person with no links sees seven quiet keys, not seven empty fields (this is what replaces the stack-of-fields).
- **Commit** is the field's own `change` (blur/Enter) — settings rows save themselves (§5a), the component adds no **Зберегти**. A **clear** key (`FlowIcon close`) sits on the same row as the copy key (rule 3: the action stays on the row, never a full-width button).
- Keys are a **role=group** with an accessible name; each key's name is `«{network} — задано»` / `«{network} — не задано»` (state never rides on colour alone — the set mark is also a text state in the name).
- No help caption under the field (§5b rule 2); the key's caption is the network name and the field's label is the same name **only because it is the one open field** (§5b rule 1 — no sibling repeats it).

## States

| State | Handling |
|---|---|
| loading | seven skeleton keys of final size, editor absent; no layout shift on arrival |
| empty (no network set) | seven quiet keys, none open |
| ready | set keys marked; the open one shows its field + copy + clear |
| invalid input | inline error under the open field (`role="alert"`), stored value untouched, the key keeps its previous set/unset mark |
| saving / disabled | field disabled, keys readable; the parent owns the «Збережено» / save-error message (group-level, as every §5a body) |
| refused by the parent | the parent re-supplies `Links` unchanged; the field is re-keyed so the box visibly reverts (the #5793 shape the booking bodies use) |

## Layout

Mobile-first (390 px): the seven keys are one line of **equal-width keys, glyph over caption**, no divider between (#7088 — spacing separates them; dividers read as noise beside the field underlines) — the same visual law as `/p/{slug}` and `/s/{slug}`'s key rows, so the editor and its public result read alike. Seven 44 px hit areas are 308 px, which always fits a phone's content width, so — unlike a public row of up to nine keys — **this row never needs `FlowKeyRow`'s grouped state or its toggle**: below the width where a caption fits (a container query on the row, ~64 px per key) captions hide on **all** keys at once (never one by one), the glyph and the accessible name stay. The open field takes the row's width less the two 44 px actions — the same width as the settings fields around it, and it never stretches under the actions. Hover and focus-visible on every key and action; the open key is `aria-expanded`.

## Not here

Persistence, the group-level save message, and the choice of which networks a surface offers (all seven today). What **#7059** (особистий профіль: аватар, повний URL з копіюванням) and **#7060** (профіль простору: адреса з мапою, вищі поля, дедуп дисциплін) still own is everything *else* in those two bodies — the social rows themselves are already on this component.
