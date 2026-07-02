# FlowOuroborosAvatar — spec

| field | value |
|---|---|
| **Type** | `FlowOuroborosAvatar` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowOuroborosAvatar.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §7 — Avatar (ouroboros) · TRC-AVATAR-OUROBOROS-001 |
| **Vocabulary** | *(identity primitive)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | `brand-assets/washi-mobile.html` (aura) |
| **Status** | design revised (smith) — ouroboros ARC dropped; plain thin ring + discipline-light AURA kept |

**Design (revised by smith, this session):** a **plain thin ring (1px, closed circle) on a tonal backing (подложка)** + serif initial + a **discipline-light aura** behind it (diffuse nebula of the person's discipline colours; intensity ← practice, hue ← disciplines). **The ouroboros geometry — 300° open arc, weighted discipline *segments*, head overlay — is dropped.** The discipline-light **stays** and is the **same treatment everywhere** — on cards it is simply a **miniature** of the profile aura. Rename candidate `FlowAvatar` (the "ouroboros" name no longer fits).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `FirstLetter` | `string` | `?` | Centre initial + `aria-label`. **EditorRequired**. |
| `Disciplines` | `IReadOnlyDictionary<string,double>` | `{}` | Element → weight (`wood`/`fire`/`earth`/`metal`/`water`). Empty ⇒ flat `--sumi-4` ring. |
| `Size` | `int` | `48` | Px. `≤36` ⇒ single dominant-colour ring (no segmentation). |

## Behaviour (revised)

- **Ring:** a single **thin 1px ring** (`--sumi-4`) — a full closed circle, **no gap, no segments** (this is the change from ouroboros).
- **Backing (подложка):** a quiet tonal disc behind the initial (`--paper-2`; frosted at hero size), so the avatar reads on any surface.
- **Discipline-light aura (KEPT):** a diffuse **nebula** of the person's discipline colours behind the disc — soft radial clouds, no defined edge. **Intensity ← practice** (novice faint → master strong); **hue ← disciplines** (via the `Disciplines` weights). Same treatment at every size — **cards show a miniature of the profile aura** (smaller blur/inset), the profile hero shows it large.
- **Initial:** serif, `currentColor`, centred; scales with size.
- **Active/focus:** ring + initial shift to `--take` (tone only).
- **Photo variant:** image fills the disc; the thin ring frames it; aura still behind.
- `aria-label` = initial / person's name; `role="img"`.

## Composition

- **Composes:** nothing (inline SVG).
- **Composed by:** `FlowFeedItem`/`FlowCard` (person accent — the circle interim → ouroboros), `Profile` hero, CRM rows, anywhere a person appears.

## Discrepancies / backlog

- **Canon §7 update** — drop the "future ouroboros open ring" direction and the weighted-arc geometry; **keep** the discipline-light aura / nebula-hero. §7 becomes: plain thin ring on a backing + discipline-light aura, same treatment everywhere (cards = miniature). Pending smith's mockup ratification. (#1884)
- **Simplify + rename the component:** `FlowOuroborosAvatar` → `FlowAvatar`; strip the 300° arc / weighted-**segment** / head-overlay drawing; **keep** the `Disciplines` parameter (now drives the aura hue, not arc segments); render the aura as a radial nebula instead. (#1884)
