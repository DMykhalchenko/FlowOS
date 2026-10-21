# SocialLinksSettings — spec

| field | value |
|---|---|
| **Type** | `SocialLinksSettings` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/SocialLinksSettings.razor` · client `Booking/StudioPublicLinkClient.cs` · link builder `Presentation/ProfileLinks.cs` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §5a, §5b (settings layout law) · [`../../component-canon.md`](../../component-canon.md) §2 (fields) |
| **Vocabulary** | Settings |
| **Board** | `canvas/Settings.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-and-mockup, then implemented under #7380 |

The «Посилання для соцмереж» group inside Settings → **Інтеграції** (`?active=integrations`,
`IntegrationsSettingsBody`, Host), below «Віджет запису» ([`BookingWidgetSettings`](../BookingWidgetSettings/spec.md)).
For each social network it gives the Host one ready link to the studio's public page, tagged so the
visits can be told apart, and a key that copies it.

Decided by the owner for the first slice (2026-10-12): plain links with UTM and copy — **not** a
platform call-to-action button, **not** a QR code. Both are later slices of #7380. The link goes to
`/s/{slug}`, the studio's public front door (`pages/s/[Slug]/spec.md` → *Purpose*: "the page a studio
puts in its Instagram bio"), and the group is open to every Host, with no Pro lock: it needs neither
the widget nor its release flag.

## Why a link and not the widget's script

The widget's `<booking-door>` is a script and a frame; a social profile accepts neither — an Instagram
bio takes one URL. So the thing a Host can put there is a link, and what FlowOS can add is that the
link says where the visit came from. The page already captures `utm_*` on landing
(`flowosAttribution`, read when a booking is made), so the tag costs the visitor nothing and the
studio sees which network brought the booking.

## Design rationale

1. **Who & where.** A Host, on a phone as often as a laptop — the profile they are about to edit is
   in the social app on the same phone. Copy must work in one tap at 390px.
2. **Primary action.** None at page level (§5b). The row finishes itself: «Скопіювати».
3. **Placement.** One row per network, in the order a studio is most likely to need them: Instagram,
   Facebook, Telegram, TikTok, WhatsApp. The row is the network's name and two keys — «Скопіювати» and
   «Показати посилання» — on one line (§5b rule 3). The link text is **not** shown by default (owner,
   2026-10-12): what the Host came for is to copy it, and a 100-character URL on a phone is noise that
   truncates anyway. «Показати посилання» opens it beneath its row, selectable, for the Host who wants to
   read or hand-copy it; «Сховати посилання» closes it.
4. **Interaction.** Each row opens and closes on its own (several can be open); the open state is not
   stored. «Скопіювати» writes the link and relabels to «Скопійовано» for 2 seconds
   (`aria-live="polite"`), exactly as the widget's code row does. Nothing is stored; there is no Save.
5. **Not adding.** No per-platform paste instructions — each app moves its profile fields, and a
   wrong instruction is worse than none; one neutral line covers all. No QR. No editable campaign
   name. No click statistics (the studio's analytics already read `utm_*`). No platform call-to-action
   button. No short links.

## Rows

| Row | Label · value · trailing control |
|---|---|
| **Instagram** · **Facebook** · **Telegram** · **TikTok** · **WhatsApp** | the network's name · «Показати посилання» / «Сховати посилання» · «Скопіювати». Open: the link beneath the row, wrapped (never ellipsised), selectable |

A neutral state line under the rows: «Вставте посилання в поле для посилання у профілі соцмережі.» /
"Paste the link into the link field of the profile." It reports what to do, not a help caption §5b
rule 2 deletes: without it the group is a list of URLs with no instruction.

### The link

`{origin}/s/{slug}?utm_source={network}&utm_medium=social&utm_campaign=profile`

- `{origin}` — the app's public origin (`IPublicOrigin`), `{slug}` — the studio's slug; rendered, not typed.
- `utm_source` is the lower-case network key: `instagram`, `facebook`, `telegram`, `tiktok`, `whatsapp`.
  `utm_medium` is `social` and `utm_campaign` is `profile` for every row — the same values on every
  studio, so reports compare.
- Only the studio's own slug is in the link — never a tenant id.

## States

| State | What renders |
|---|---|
| **Loading** | three row-height skeletons |
| **Ready** | the five rows and the state line |
| **No public address** (the studio has no slug yet) | in place of the rows, the state line «Задайте адресу студії, щоб отримати посилання» / "Set the studio's address to get the links" |
| **Load failed** | `FlowErrorState` with retry |
| **Copy not available** (not a secure context) | the key does nothing and the label does not change; the link stays selectable by hand — the same limit as the widget's code row |
| **Forbidden** | the body's existing `IntegrationsSettings.ForbiddenBody` — this group adds nothing to it |

## Accessibility

- A `<section>` labelled by its heading; the rows are a list. Each key is named with its network
  («Скопіювати посилання для Instagram»).
- «Показати посилання» is a disclosure button: `aria-expanded`, `aria-controls` the link's id, named with its network
  («Показати посилання для Instagram»). The open link is selectable text in a focusable element
  (`tabindex="0"`), never only a button's payload; copying does not depend on opening it.
- All targets ≥ 44px. At 390px both keys sit on the network's line; the open link wraps beneath it.

## Composition

- **Composes:** `FlowErrorState`. It uses the group's own row markup, the language of `BookingWidgetSettings`.
- **Composed by:** `IntegrationsSettingsBody`.

## Strings (new — `AdminResource`, prefix `SocialLinks.`)

| Key | uk | en |
|---|---|---|
| `SocialLinks.Heading` | Посилання для соцмереж | Links for social networks |
| `SocialLinks.Copy` · `.Copied` | Скопіювати · Скопійовано | Copy · Copied |
| `SocialLinks.CopyFor` | Скопіювати посилання для {0} | Copy the link for {0} |
| `SocialLinks.Show` · `.Hide` | Показати посилання · Сховати посилання | Show link · Hide link |
| `SocialLinks.ShowFor` · `.HideFor` | Показати посилання для {0} · Сховати посилання для {0} | Show the link for {0} · Hide the link for {0} |
| `SocialLinks.Hint` | Вставте посилання в поле для посилання у профілі соцмережі. | Paste the link into the link field of the profile. |
| `SocialLinks.NoSlug` | Задайте адресу студії, щоб отримати посилання | Set the studio's address to get the links |
| `SocialLinks.LoadFailed` | Не вдалося завантажити посилання | Could not load the links |

## Discrepancies / backlog

- **The link does not fix #7378.** That bug (the page opened from Instagram showing sign-up first) is
  about what the page does, not about which link is pasted; the links here only make the source visible.
- **A platform call-to-action button and a QR code** are the next slices of #7380.
- **«Скопіювати» needs a secure context** — see *States*.
