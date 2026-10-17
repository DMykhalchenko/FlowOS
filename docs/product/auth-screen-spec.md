# Auth screen — sign-in / registration (behaviour spec)

Trace ID: TRC-UI-AUTH-001
Status: SPEC (owner 2026-06-21). Behaviour and rules for the FlowOS auth screen. The visual mockup is
held by the owner; this document is the authoritative behaviour. Build FROM here + the control language.
Companion: TRC-UI-CONTROLS-001 (control language), TRC-UI-LIGHTNESS-001 (lightness), TRC-SHELL-001 (dock).
Route: `/account/sign-in` (registration is the SAME screen, not a separate route).

---

## Shape of the screen

One screen, vertically: **logo (top)** → **fields** → **3-button dock-plate (bottom of the form)** →
fine print. There is **no separate Вхід/Реєстрація switch at the top** — mode is carried by the buttons
(see below). Public surface, OUTSIDE the app shell (no nav-dock here; the user is not signed in yet).

### Logo
The product **wordmark**, mono, inline SVG with `currentColor` (`color: var(--sumi)`) so it flips with
the theme. It replaces both an icon and any "FlowOS" text. **No aura** behind it on auth (kept clean).

### Fields (live lines — per TRC-UI-CONTROLS-001)
- Sign-in: **Пошта**, **Пароль** (password has a quiet show/hide eye, no volume).
- Registration: adds **Імʼя** (minimal registration — email + password + name; everything else goes to
  onboarding, since settings = onboarding).
- Each field = bottom line only, floating label (`:not(:placeholder-shown)`), underline grows
  `scaleX 0→1` from centre in take with minimal glow on focus. No box.
- Sign-in shows **Забули пароль?** (quiet text link); registration does not.

## The 3-button dock-plate

The three buttons sit on ONE plate that uses the **nav-dock language** (TRC-UI-CONTROLS-001 → nav-dock):
a grouping plate, no border, no shadow, vertical hairline separators between buttons, compact. **Three
buttons of equal form/width.** The three buttons ARE the three real user flows on this screen:

| Slot | Button | Role |
|---|---|---|
| 1 | **mode-toggle** | Shows where-to-go, not where-you-are. In sign-in mode it reads **«Реєстрація»** (go register); in registration mode it reads **«Вхід»** (go back to sign-in). Tapping it switches the form mode. |
| 2 | **«Соцмережі»** | Opens the identity-provider options. |
| 3 | **confirm** | The action. Label = the current mode: **«Увійти»** in sign-in, **«Зареєструватися»** in registration. The current state is therefore READ OFF this button — no separate mode indicator is needed. |

### Press / active feedback — SAME as the nav-dock
Every button on this plate uses the **identical recessed-key feedback as the nav-dock**
(TRC-UI-CONTROLS-001): on `:active`/active, **tone-shift inward** (`--key-press`) + the button **content
sinks 1–1.5px**. **No outer shadow, no frame, NO fill plate** behind any key. The separators do not move;
only the key content sinks. This is the piano-key feel from the dock, applied here.

### NO fill on the plate
Per TRC-UI-CONTROLS-001, **there is no fill on a dock-plate.** The confirm (accent) button is marked by
**tone/colour** — take-coloured text + take icon + heavier weight — exactly like the dock's active key.
Do not give confirm a take-filled pill. The action is read from its label, not from a coloured fill.

## Identity providers («Соцмережі»)

- Providers: **phone-OTP, Google, Meta, GitHub** — each rendered **only when available**:
  - Google / Meta / GitHub appear **only when that provider's token is configured** (no token → the
    option is absent entirely, not a disabled stub).
  - **Phone-OTP** appears **only when OTP login is implemented** (not yet — so currently absent).
  - Today's actual state: email + password only; «Соцмережі» reveals whatever providers are currently
    available (may be none).
- **Mobile rule (TRC-UI-CONTROLS-001):** on mobile, «Соцмережі» opens the provider list as a
  **bottom-sheet that slides up from the bottom** (same as the calendar date mini-menu) — grip handle +
  scrim. On wider screens (tablet/web) it may be an inline plate group instead.
- Provider rows: a grouped plate, hairline separators only between neighbours, real provider marks
  (not placeholder circles).

## Mode behaviour

- Default mode = **sign-in**.
- mode-toggle flips sign-in ⇄ registration: the **Імʼя** field appears/disappears, **Забули пароль?**
  shows only in sign-in, the mode-toggle label flips («Реєстрація» ⇄ «Вхід»), and the confirm label flips
  («Увійти» ⇄ «Зареєструватися»). No layout jump beyond the one field.

## Future growth (must not require re-layout)

The plate + provider sheet must absorb new options without restructuring: when a provider token is added
or OTP ships, its button simply appears in the «Соцмережі» sheet. The 3-button plate itself stays 3
buttons; only the provider sheet grows.

## CODE / IMPLEMENTATION FLAGS

1. Build from the Phase-2 primitives in TRC-AI-PROMPT-UIIMPL-001: `FlowLineField`, `FlowPlate`/dock-key,
   bottom-sheet. Reuse the nav-dock key component/behaviour for the three buttons — do NOT reimplement a
   different press effect; it must match the dock exactly (`--key-press` tone-shift + 1–1.5px content sink,
   no shadow, no fill).
2. Mono wordmark = inline SVG + `currentColor`. Provide it as a shared component (also used in the header).
3. Provider list is data-driven: render a provider button only if its token/capability is present. Phone-OTP
   gated on OTP availability. No disabled stubs.
4. Registration writes only email + password + name; redirect to onboarding for the rest.
5. Honour the contrast floor (TRC-UI-LIGHTNESS-001): the confirm accent (take tone) and field lines must
   stay legible on a weak Android screen.
6. `prefers-reduced-motion`: underline-grow and any sheet animation go static/instant.

## A number held by an email account (DEC-365, #7378)

A phone proved by SMS that an unconfirmed, email-keyed account holds is claimed by a letter to that account's email, and both doors answer only after the code. Screens: [`sign-in/spec.md`](../ui/pages/account/sign-in/spec.md) (`?claim=sent`), [`phone-claim/spec.md`](../ui/pages/account/phone-claim/spec.md) (the letter's links).
