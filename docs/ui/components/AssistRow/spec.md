# AssistRow — spec

| field | value |
|---|---|
| **Type** | `AssistRow` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/AssistRow.razor` (+ `.razor.css`) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a — the feed row law · §0 (lines, not boxes) |
| **Mockup** | none — the row *is* the §6a row; a second drawing of it would be a second source of truth |
| **Status** | spec-done (#2446 — the component shipped long before this spec; written by reading the `.razor` + `.razor.css`, not from intent) |

## What it is

**The one action that wears the row.** Everywhere the product offers a next move inline — an empty feed's suggestion, a settings line, a create-menu entry, a link out of a detail sheet — it is this component, rendered on the **same row law as a real feed item** (§6a: icon avatar · context eyebrow · title · detail · trailing affordance). That is the point: an action is not a button pasted onto a list, it is a row that happens to act.

Two things separate it from an event row, and both are deliberate:

- its title is **take-coloured** — that is what marks a row as *an action* rather than *a fact*;
- it **never takes the «зараз» focus border**. Focus is the scroll-centre law for real event rows; an assist has no place on the time axis and must not pretend to one.

## API

| parameter | type | notes |
|---|---|---|
| `Icon` | `string` *(required)* | `FlowIcon` name for the neutral action avatar. |
| `Title` | `string` *(required)* | The take-coloured action title. **Truncates with an ellipsis** (the `Types` variant wraps) — see *A title that does not fit* below. |
| `Context` | `string?` | Eyebrow above the title. |
| `Detail` | `string?` | A **fact or state** under the title, at most **40 characters** (uk), one line — see *Detail: a fact, not a caption* below. An action row has none. |
| `Href` | `string?` | Navigation target — used when `OnClick` is not set. |
| `OnClick` | `EventCallback` | When set, the row renders as a `<button>` instead of an `<a>`. |
| `Submit` | `bool` | The row is a `<button type="submit">` that posts the surrounding `<form method="post">` (#2760) — the third row-law verb (navigate / handle / **submit**), for a full-page POST that must run *before* any circuit connects (a facet activation that refreshes the auth cookie server-side, which an `OnClick` circuit callback cannot). Mutually exclusive with `OnClick`. |
| `Menu` | `bool` | The row opens a menu/dialog → `aria-haspopup="dialog"`. |
| `Trailing` | `RenderFragment?` | **Replaces the chevron.** A «Змінити» button, a switch, a value — this is what turns a navigable row into an inline-action / self-saving settings row (§6a, and the settings law §5a: each row saves itself). |
| `ImageSrc` | `string?` | A picture drawn in the avatar disc **in place of** `Icon` (#7149: a studio's logo on a notification-space row); `null` keeps the icon, so the caller passes the logo when it has one and nothing otherwise. The disc clips it (`overflow:hidden`, `object-fit:cover`); `alt=""` — the title names the thing. |
| `DetailContent` | `RenderFragment?` | Markup **in place of** `Detail`'s plain text, for a detail that is a set of state indicators rather than a sentence (#7055: the per-channel dots on a notification row). Wins over `Detail` when both are set; rendered as `.asr-detail--rich`, which **wraps** instead of clipping so an indicator suffix is never cut. A sentence still belongs in `Detail`. |
| `TitleAddon` | `RenderFragment?` | A status badge **on the title line, right after the title** (#7147: «Google · Не привʼязано» on the Security tab) — the state reads as a property of the name rather than as a second line under it. Set, it replaces the detail line's job for that state; the row stays one line tall. The title still truncates first (`min-width: 0`), the badge never does. |
| `Static` | `bool` | **The row states a fact and offers no action.** No chevron, no link, no trailing control — see *The fact row* below. |
| `Variant` | `string?` | **Which board draws the row** (#8759). `null` — the feed row, board `Actual` (36px disc). `"Settings"` — a settings tab, board `Security`: 34px disc ringed in ink at 45 %, 18px glyph, 15px **ink** title, 56px row on the flat `--line-row`; the action is the caller's text control in `Trailing` (14px / 600), not the title colour. `"Create"` — the «Створити заняття» row, boards `Main` / `FeedNarrowedDark`: 40px disc with a 1px take outline, 18px plus, take title, **no chevron** — a chevron says «opens something» and this row creates. `"Types"` — «Окремі сповіщення», board `NotifTypes` (#11551): **no avatar disc and no side inset**, 16px ink title, 13px detail, 56px row on `--line-row`, and the detail **wraps** (see *Detail*). `Icon` is not drawn. Rows that have no board are not given a variant; they wait for a board (audit T9). |

## Detail: a fact, not a caption (#7162)

`Detail` is clipped to one line (`white-space: nowrap; overflow: hidden; text-overflow: ellipsis`) — **except in the `Types` variant**, where a line that does not fit wraps to the next and is never cut off (owner 27.11,
#11551, board `NotifTypes`): a switch row of «Окремі сповіщення» says what the switch covers, and the «Оплата» line is longer than the budget below. Everywhere else a sentence
longer than the row shows its first words and an ellipsis — on a phone it is simply not read. The rule that
follows (owner ruling 2026-10-08, component-canon §4b):

- **An action row has no `Detail`.** A row with an `Href` or an `OnClick` — «Додати подію», «Запросити учня»,
  «Знайти заняття» — is titled by the act. What the person needs before or while acting is on the page it
  opens.
- **A `Detail` states a fact or a state, in at most 40 characters of uk text** (it fits one line at 360px beside
  the avatar and chevron): a status, a count, a value. Longer is deleted, or shortened to the fact it carries —
  never to a slightly shorter sentence that still clips.
- **`DetailContent` is exempt**: it wraps by design (indicator dots, a suffix), and a sentence still belongs in
  `Detail`.
- **Guard:** `AssistRowDetailBudgetGuardTests` resolves every `Detail="@…Localizer/Shared["Key"]"` on an
  `AssistRow` to its uk value and fails above the budget.

## One act, one row per feed (#7162)

A feed — one cell of the ring, or one day panel of the calendar — never shows two assist rows that do the same
thing under two names. «Додати подію» and an empty-cell «Створити заняття» both open the same create form; the
cell renders the first and the provider's create cards are dropped beside it (`FeedPage.ResolveAssist`). The test
is the behaviour (the destination or the handler), not the wording.

## Avatar glyph size (#7181)

The glyph is drawn at **26px inside the 44px disc** (was 19px, which left the disc mostly empty and the glyph
hard to read — owner, 2026-10-08). 26px is the `md` optical tier of `FlowIcon`; the disc, its ring and its
size are unchanged.

## Which icon means what (#7181)

The avatar glyph is the only thing that tells two rows apart at a glance, so it names the **function**, not the
surface. `plus` had become the default for every row that adds, invites, proposes or imports (19 uses, measured
2026-10-08); `bell` stood for a surface, a channel and a notification type alike. The rule: **one function, one
glyph; two functionally different rows never share one without a stated reason.** `plus` means *create a new
thing of this list's kind* and nothing else.

| Function | Glyph (semantic name) | Replaces | Note |
|---|---|---|---|
| Create a new item of the list's own kind (event, path, page, product, plan, slot, booking, client, room, instructor) | `plus` | — | the only use of `plus` |
| Invite a person (student, practitioner) | `person_add` | `plus` | |
| Share / copy an invite link | `share` → `check` once copied | — | unchanged |
| Propose a time | `schedule` | — | unchanged |
| Propose a lease to a host | `collaboration-lease` *(new)* | `plus` | a collaboration kind — see the handshake family below |
| Find a class / widen a search | `search` | — | unchanged |
| Join a waitlist | `waitlist` | `plus` | |
| Place an order | `shopping_cart` | `plus` | |
| Import slots | `import` *(new)* | `content` | |
| Record a payment | `receipt` | `plus` | |
| Start a checkout | `payment` | — | unchanged |
| Rent charges | `collaboration-rent` *(new)* | `payment` | a collaboration kind |
| Collaborations (the list) | `studio-collaboration` — a **handshake** | two circles | owner ruling 2026-10-08: everything collaboration is a handshake |
| Join a studio as practitioner | `collaboration-join` *(new)* — handshake + plus | `studio-collaboration` | |
| Connect a calendar | `calendar` | — | unchanged |
| Bind an external account (Google, Facebook, provider) | `link` | — | shared on purpose: one function, different providers |
| Passkey | `key` *(new)* | `link` | |
| Locked behind Pro (shop, payments) | `lock` | `lock_open` | `lock_open` on a locked row said the opposite |
| Pro tariffs | `crown` | — | unchanged |
| **Inbox** (header entry, `/me/notifications`, its empty state) | `inbox` *(new; the `mail` envelope drawing)* | `bell` | |
| Notification type / alert | `bell` | — | `bell` now means an alert, never the inbox |
| Quiet hours | `moon` | `bell` | |
| Digest | `digest` *(new)* | `mail` | |
| Email channel | `mail` | — | same envelope as the inbox on purpose: email *is* the inbox's channel |
| Telegram channel | `telegram` | `send`, `bell` | |
| Operational defaults | `settings` | `bell` | |
| Notification space (a studio's rows) | `home` | `bell` | the studio logo, when there is one, still replaces it via `ImageSrc` |
| Send notifications | `send` | — | unchanged |

**The handshake family.** Collaboration glyphs share one handshake outline and differ only by a corner mark: none (the list), a plus (join), a building (lease), a coin (rent charges). A new collaboration kind adds a mark, never a second base glyph. The outline is Lucide's *handshake* (ISC licence, compatible with Apache-2.0) redrawn as inline strokes.

New names are added to the icon registry as thin-line, no-fill bodies under **semantic** names (FlowIcon spec §8),
never a Solar glyph name at a call site. A glyph taken from the Solar *linear* set carries its licence (MIT,
`@iconify-json/solar`, already the registry's declared source) in the registry's `_meta`.

## A title that does not fit (#5169)

**Exception — the `Types` variant (#12903, boards `NotifTypes`, `NotifSpaceDefaults`).** A switch row is not a unit the feed or the drum lays out by, and its title is the whole meaning of the row («Email увімкнено за замовчуванням»), so there the title wraps to the next line and is never cut off, like its `Detail` (owner 27.11, #11551; board ratified 15.12). The host's and the teacher's list of notification kinds («Сповіщення студії», `Settings` rows) wraps its titles for the same reason (#13448, owner 24.12); it is set on that list, not on the variant. Everywhere else the rule below stands.

**The title clips to one line and ends in an ellipsis** — the same `white-space: nowrap; overflow:
hidden; text-overflow: ellipsis` the `Detail` line has always carried. Owner ruling, Danylo,
2026-09-05, choosing truncation over wrapping: a wrapping title changes the row's HEIGHT, and this
row is the unit a feed, a settings list and a drum all lay out by — one long value would push its
neighbours and, on the drum, move rows off the scroll centre the «зараз» law positions them on.
Truncation keeps the row law's one certainty: every row is the same height.

**What went wrong without this rule.** The guards lived on `.asr-detail` and on nothing else, and the
flex layout around them is *correct* — `.asr-body` carries `min-width: 0` so it can shrink,
`.asr-trailing` carries `flex: 0 0 auto` so it will not. So the BOX measured right while the CONTENT
escaped it: an email address has no spaces, nothing can wrap it, and nothing was clipping it. It ran
under the trailing button and, on the notification rows, under two more pieces of text
(«Підписники» and «Повідомлення» on staging, 2026-09-05).

**Why nothing caught it.** It is visible only when a title is both longer than the row and unbreakable
— demo data with short names renders perfectly — and a bUnit component test computes no layout at
all, so no existing test could have failed. A live viewport at 390px is the only instrument that
answers this question.

**The cost this rule accepts, stated rather than hidden:** an ellipsis hides part of an identifier,
and on the followers row that identifier is how you tell one person from another before blocking
them. Where a surface needs the whole value legible, the answer is to give the row a `Detail` line
carrying it, or a different surface — not to let the title overflow.

## The fact row (#2677)

Every shape above **acts**: it navigates, it opens, or it holds a control that saves. There was no shape for a row that simply **says something true** — and a settings surface needs one. Email delivery has no «connect»: nothing to bind, nothing to authorise, no consent to give. The address is the one you signed in with. The row exists to tell you *where mail goes*, and that is the whole of it.

Rendered as an action row anyway, it lied twice over: an `<a href="">` that navigates nowhere, wearing the chevron that means *"this opens something"*. A row with no action is not an unfinished row when there is no action to take — but an affordance that does nothing is a promise the surface cannot keep, and that is worse than a plain sentence.

So `Static` renders the inert `asr--static` wrapper with **no chevron and no trailing slot**. The take-colour title still marks the row as belonging to the row law (§6a); it is the *chevron*, not the colour, that promises an action.

Use it for a fact the person cannot change from this row. If they can change it, it is not a fact row — give it the `Trailing` control (§5a: each row saves itself) or an `Href`.

## Element, by the four shapes it takes

The wrapper is chosen from the parameters, and the choice is a correctness question, not a style one:

| shape | when | why |
|---|---|---|
| `<button type="submit">` | `Submit` is set | The row submits the `<form method="post">` it sits inside. A `type="submit"` posts with plain HTML, before any Blazor circuit connects — which is the whole point for a facet activation whose endpoint must refresh the auth cookie (a circuit callback cannot). Mutually exclusive with `OnClick`: a row is one act. |
| `<button>` | `OnClick` is set | An action that stays on the page is a button, and `aria-haspopup` tells a screen reader it opens something. |
| `<div class="asr asr--static">` | `Trailing` is set and there is no `Href` | The row itself is **not** interactive — the *trailing control* is. A `<button>` wrapper around a nested `<button>`/switch is invalid HTML, so the wrapper is inert and the control inside it does the acting. |
| `<div class="asr asr--static">`, no chevron | `Static` is set | The **fact row** above. Inert wrapper, because there is nothing to act on — not even a trailing control. |
| `<a>` | otherwise | A row that goes somewhere is a link, and a link is what the browser already knows how to open in a new tab. |

## States

`default` · `hover` · `focus-visible` · `active` — and **no disabled state**: an assist that cannot be acted on is not rendered. Touch target is `min-height: 44px` (§1). The chevron is the row's *"this opens something"* affordance and is replaced, not accompanied, by `Trailing` — and **absent entirely on a `Static` row**, which promises nothing. A `Static` row takes no hover/active state either: there is nothing to press.

## Discrepancies

- **No `disabled` shape exists.** §1 asks every interactive element to implement `disabled`; this one does not, and that is arguably right (an unavailable next-move should be absent, not greyed), but the § does not say so. Recorded rather than resolved: it is a canon question, not a component bug.
- **WCAG AA contrast fix (#3393)** — `.asr-ctx` (`--sumi-3`, 2.96:1) and the take-coloured `.asr-title` (plain `--take`, 3.6:1) were both under the 4.5:1 floor on `--paper`. Re-pointed to `--sumi-2`/`--take-ink` (`docs/ui/design-tokens.md`) — same washi palette, darker tier; the "take-coloured title marks an action" rule (§ above) is unchanged, just legible now.
