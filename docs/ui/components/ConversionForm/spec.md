# ConversionForm — public locale-density conversion form — component spec

Board: `canvas/BringFlowOS.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

Trace IDs: TRC-GROWTH-001, TRC-SEO-001 · Issue: #2635 · Parent: #453

## Purpose — the locale-density play, not "request access"

A **public, unauthenticated** lead-capture form whose job is the **locale-density play** (owner decision, 2026-07-15; `docs/product/target-audience.md` §Coverage map, `growth-and-external-integrations.md` §16): capture a **practitioner by locale** in a city where FlowOS has **no density yet**.

FlowOS scales **opposite** to ordinary SaaS — a presence feed (relationship × slots) is dead unless, in *one* locale, several practitioners + hosts + students arrive at once. So the one lead worth capturing on a public surface is a practitioner in a low-density city: capturing *them*, keyed on **city**, is what «locally, up to density» needs.

**This is explicitly NOT** a studio sales lead, a generic «contact us», or a «request access» form. Those are the pre-pivot motion that #1410 retired (the landing's primary CTA now leads to the free practitioner kernel — a person starts *using* FlowOS; that is the real conversion). A «request access» form would quietly re-introduce the retired model in the one place a visitor meets us. Building it that way is the anti-goal.

## Scope — platform-level, not per-tenant (resolves the body's open question)

The form is a **single shared platform-level** surface, **not** a per-tenant instance. The locale-density job settles the question the issue body left open: the lead is not converting *toward a studio* — there is, by definition, no density (no studio) in their locale yet. The captured lead is a **platform-owned** record keyed by locale, feeding the platform's coverage-map expansion. No tenant/role gating on submission (it is unauthenticated); the record carries **no `TenantId`** — it is platform-scoped, like other platform-level growth data.

## Archetype — §4a Form, adapted for a public standalone page

It is the **Form archetype** (`component-canon.md` §4a): flat line-fields under a header, a bottom action, ≤ ~560px, no bordered card, no full-width button. **Adaptation:** §4a's action lives on the shell's `ShellDockState` dock — but this page is **public, outside the authenticated shell**, so it uses §4a's *visual language* (flat line-fields; a foot action with the dock geometry — blurred `--dock`, radius 16, take-coloured confirm key in the thumb-zone) as a **standalone** foot action, not a `ShellDock` key. This is the first public instance of §4a; the adaptation is intentional and recorded in §4a's cross-reference.

## Component inventory

Public page (`[AllowAnonymous]`, mobile-first) · header (eyebrow · serif title · subtitle) · four flat line-fields — **Ім'я · Email · Місто · Практика** (`Місто` is the crux, with a hint explaining why locale is asked) · a standalone foot action «Залишити контакт» (take confirm). On success the form is replaced **in place** by the submitted state.

## Behaviour

- **Fields:** name (required), email (required, validated), **city/locale** (required — the capture key), discipline (a group of **radio chips**, D47-L4; optional). No studio/business/payment fields.
- **Submit** creates a **platform-owned lead record** (locale + practitioner contact + discipline) and attaches the **first-touch attribution** already captured by #2634 (`AttributionCookie` — UTM/referrer), the same first-touch context attached to `FlowOSUser`/`Booking`. Attribution is read server-side from the cookie, never a form field.
- **Submitted confirmation** is **locale-density-specific**, not a generic «thanks»: it tells the practitioner they are *first in their locale* and FlowOS reaches out when density is near — because that is the true next step, and a generic thanks would misrepresent the offer.
- **Idempotency / abuse:** a public unauthenticated POST, guarded on two axes. **Dedupe** by `(email, lower(city))` (below). **Rate-limit (#2886):** the endpoint carries a dedicated per-IP throttle — the `"conversion"` rate-limiter policy (`SecurityExtensions`), default **5 requests / 10-minute window per IP**, far below the 60/min anonymous browsing limit — so a genuine practitioner leaving one contact is never blocked, while a source flooding UNIQUE `(email, city)` rows past the dedupe index is rejected (429, surfaced as a redirect to `/error/429`) before the handler runs, persisting nothing. Config-driven and toggleable via `RateLimiting:Conversion:{Enabled,PermitLimit,WindowMinutes}`.

## The owner's request form — layer 2/3 of #7575 (DEC-312)

Boards: `canvas/BringFlowOS.html` (the form, phone = desk), `BringFlowOSError.html` (the summary and the field errors), `BringFlowOSDone.html` (the confirmation). The page draws these; the earlier locale-density form described above is no longer on the page (the flag `Release.Conversion.OwnerRequest` is removed, #10828 layer 6b). The endpoint still takes the earlier payload.

- **Fields, in the board's order:** the role as a radio group — «Я власник» (chosen), «Я викладач», «Я учень» — then «Назва простору», «Місто», «Як з вами звʼязатися» (one field: a phone or a Telegram handle with `@`), then «Що далі» with its three steps, the consent line and the key «Надіслати». No name of a person, no e-mail, no discipline.
- **Consent** is the act of pressing «Надіслати»; the line above the key says the contact is used only to answer the application, kept while it is open and anonymised when it is closed (DEC-323). The line is drawn on `BringFlowOS` (owner, PR #8574); the term is DEC-323's own, not a figure from #1411.
- **Errors:** the server returns `?error=role,space,city,contact`; the page shows the summary «Перевірте N поля:» (one · few · many forms) whose names link to their fields, and under each failed field the line with the «!» mark. The role, the space and the city are put back; **the contact never is** — a phone in a query string lands in logs and history — so a retry asks for it again.
- **Confirmation:** «Заявку надіслано» and «На головну» as the foot key; carries the `generate_lead` marker the earlier confirmation carried.
- **The key** waits for the space, the city and the contact (`conversion-form.js`); the form is still a native `POST` and works without it.

## Required states (frontend-ux Step 3 — full set)

| State | Handling |
|---|---|
| default / hover / focus-visible | line-field underline; focus grows the line to `--take` (§0 — the line is alive) |
| active / disabled | submit disabled until name + email + city are non-empty & email parses |
| loading | submit shows a spinner/«Надсилаємо…» while the POST is in flight (no double-submit) |
| validation failure | per-field inline (`--ouchre` line + message), never toast-only (§4a) |
| submitted | form replaced in place by the locale-density confirmation |
| error-with-retry | a failed POST shows an inline error + keeps the entered values so the practitioner can retry |

## Accessibility & mobile (frontend-ux Step 4)

- ≤ ~560px column; body ≥ 16px (no iOS zoom); touch targets ≥ 44px; submit in the thumb-zone.
- AA contrast in **both** themes (tokens only — no hardcoded hex); status by text + colour, never colour alone.
- Native `<input type="email">` on touch. **No native `<select>`** (D47-L1, L4): the page is a static SSR form with no circuit, so the discipline is a group of radio chips that works without JS. No hover-only affordance.

### The discipline field — D47-L4 (decided 2026-10-16, the remainder of #7662)

A `fieldset` with a `legend` («Практика»), one `input type="radio" name="Discipline"` per option inside a `label` drawn as a chip; the selected chip carries the ✓ of D47-L2 and the take colour. Rules, all from the decision:

- **Optional, and a radio cannot be un-picked — so «none» is a chip.** The group opens on a fifth chip **«Не вказувати»** (`value=""`, first in the row, selected by default and after an error round-trip with no `?discipline=`). A native `select` had an empty option for this; a radio group has no way back to «nothing» without JS, so a visitor who tapped a practice by mistake would be stuck with it. The server already reads an empty `Discipline` as «not given», so nothing changes there.
- **Four practices today** (Йога · Пілатес · Коучинг · Інше), plus the «none» chip above. **More than eight needs a separate owner decision** (D47-L4) — this is a small curated set on purpose (a low-friction lead, not a profile).
- **The error round-trip keeps the choice:** `?discipline=` re-checks the chip whose value matches.
- **Touch target ≥ 44 px** per chip; keyboard: arrows move within the group, the focus ring is `:focus-visible`; the chips never wrap in a way that hides one (they wrap onto the next line).
- **No JS.** The native radio group is the whole mechanism.
- Verified at 390px and 1440px, both themes (screenshots in the PR).

## Canon cross-reference

Add to `component-canon.md` §4a as the **first public instance** of the Form archetype (public lead capture), noting the standalone-foot-action adaptation (no `ShellDock` on an unauthenticated page).

## Resolved in implementation (#2635)

- **Persistence:** a `ConversionLead` aggregate in the **Platform** module — actor-less *and* tenant-less (implements neither `IPlatformOwned` nor `ITenantOwned`, the same marker-less shape as `Tenant`), because the visitor has no account and their locale has no studio. Fields: `Name`, `Email` (validated VO), `City` (the capture key), optional `Discipline`, first-touch `AttributionInfo?`, `SubmittedAtUtc`. Table `platform.conversion_leads`.
- **Route:** `/bring-flowos` — a static-SSR page under `LandingLayout` (`[AllowAnonymous]`), posting to the `POST /public/conversion` endpoint (PRG: `?done=1` on success, `?error=<fields>` + preserved values on validation failure). Attribution is read server-side from the `flowos-attribution` cookie, never a form field.
- **Entry point:** a quiet link in the landing footer («Нас немає у вашому місті?» / "Not in your city yet?") — deliberately secondary, so it never competes with the practitioner-first primary CTA (#1410).
- **Dedupe:** idempotent by `(Email, City)` — the application handler checks first, backed by a DB unique index `uq_conversion_leads_email_city`; a double-submit returns the same success state, never a duplicate lead.
