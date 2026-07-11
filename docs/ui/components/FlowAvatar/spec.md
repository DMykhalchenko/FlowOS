# FlowAvatar — spec

| field | value |
|---|---|
| **Type** | `FlowAvatar` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowAvatar.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §7 — Avatar (nebula) · TRC-AVATAR-001 |
| **Vocabulary** | *(identity primitive)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | [`./mockup.html`](./mockup.html) (aura) |
| **Status** | ratified (smith) — discipline colour NEBULA (filaments from behind core, depth), FlowAvatar |

**Design (revised by smith, this session):** a **plain thin ring (1px, closed circle) on a tonal backing (подложка)** + serif initial + a **discipline-light aura** behind it (diffuse nebula of the person's discipline colours; intensity ← practice, hue ← disciplines). **The nebula geometry — 300° open arc, weighted discipline *segments*, head overlay — is dropped.** The discipline-light **stays** and is the **same treatment everywhere** — on cards it is simply a **miniature** of the profile aura. Rename candidate `FlowAvatar` (the "nebula" name no longer fits).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `FirstLetter` | `string` | `?` | Centre initial + `aria-label`. **EditorRequired**. |
| `Disciplines` | `IReadOnlyDictionary<string,double>` | `{}` | Element → weight (`wood`/`fire`/`earth`/`metal`/`water`). Empty ⇒ flat `--sumi-4` ring. |
| `Size` | `int` | `48` | Px. `≤36` ⇒ single dominant-colour ring (no segmentation). |

## Behaviour (revised)

- **Ring:** a single **thin 1px ring** (`--sumi-4`) — a full closed circle, **no gap, no segments** (this is the change from nebula). ⚠ **Canon intent, not shipped** — see the live ring/backing discrepancy below.
- **Backing (подложка):** a quiet tonal disc behind the initial (`--paper-2`; frosted at hero size), so the avatar reads on any surface. ⚠ **Canon intent, not shipped** — see below.
- **Discipline-light aura (KEPT):** a diffuse **nebula** of the person's discipline colours behind the disc — soft radial clouds, no defined edge. **Intensity ← practice** (novice faint → master strong); **hue ← disciplines** (via the `Disciplines` weights). Same treatment at every size — **cards show a miniature of the profile aura** (smaller blur/inset), the profile hero shows it large.
- **Initial:** serif, `currentColor`, centred; scales with size.
- **Active/focus:** ring + initial shift to `--take` (tone only).
- **Photo variant:** image fills the disc; the thin ring frames it; aura still behind.
- `aria-label` = initial / person's name; `role="img"`.

## Composition

- **Composes:** nothing (inline SVG).
- **Composed by:** `FlowFeedItem`/`FlowCard` (person accent — the circle interim → nebula), `Profile` hero, CRM rows, anywhere a person appears.

## Discrepancies / backlog

- **LIVE — canon §7 and the component disagree about the ring + backing (canon-rot sweep #2460).** Canon [§7](../../component-canon.md) states the default avatar is "a plain thin **1px closed ring** (`--sumi-4`) + serif initial on a **frosted-glass backing** (подложка)". `FlowAvatar.razor` renders **neither** — no ring element and no backing disc anywhere in the SVG (`FlowAvatar.razor:14-76`): only the discipline nebula (blurred filaments + radial aura) and a soft `--paper-1` core gradient with no edge. The aura half matches; the ring/backing half does not exist. **Canon and code contradict each other and one of them must change** — either the component grows the ring + frosted backing, or §7 drops them and ratifies the edgeless nebula-core as the default. This is a **design decision for smith**, not an implementation bug; it is recorded here, not decided.
- ~~**Canon §7 update** — drop the "future nebula open ring" direction and the weighted-arc geometry; keep the discipline-light aura. Pending smith's mockup ratification. (#1884)~~ **RESOLVED** — the §7 update landed: canon now says the ring is a closed circle with "**no segmented arc**" and carries an explicit "**No nebula ring** … dropped (smith)" clause (canon-rot sweep #2460).
- ~~**Simplify the component:** strip the 300° arc / weighted-**segment** / head-overlay drawing; keep the `Disciplines` parameter (now driving aura hue); render the aura as a radial nebula instead. (#1884)~~ **RESOLVED** — `FlowAvatar.razor:14-76` is already the radial/filament nebula; no arc, no weighted segments, no head overlay remain, and `:83` still takes `Disciplines` (canon-rot sweep #2460).
