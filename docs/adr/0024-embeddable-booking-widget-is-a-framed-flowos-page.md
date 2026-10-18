# ADR-0024: The Embeddable Booking Widget Is a Framed FlowOS Page Behind a Thin Loader

Trace ID: TRC-ADR-0024
Status: Accepted (owner, 2026-10-10)
Related: #7229 (this decision and the Feature it gates), #5442 (parent epic — acceptance criterion 1 is
this ADR), #6210/#6215 (the phone-proven guest booking path the widget reuses), #5032 / ADR-0021 (the
public API for third-party apps — deliberately *not* what the widget is built on), ADR-0008 (Blazor
Server, one `web` container), ADR-0014 (scope isolation in a circuit), #2971 (the Telegram Mini App —
the one existing framing exception, and the shape this one copies),
`docs/ui/pages/s/[Slug]/book/[SlotId]/spec.md` (the booking path's canon)

## Context

Owner ruling 2026-09-09 (#5442): a studio that already has a website must be able to take bookings on
it. FlowOS has no embeddable surface today, and every default in the app points the other way:

- **Framing is refused app-wide.** `SecurityHeadersMiddleware` sends `X-Frame-Options: DENY` and
  `frame-ancestors 'none'` on every route except `/telegram-miniapp` (#2971), which gets an enumerated
  ancestor list and no `X-Frame-Options` at all, because that header cannot express an allowlist.
- **CORS is an allowlist** (`Security:AllowedOrigins`); nothing anonymous is callable cross-origin.
- **There is no public JSON API.** Public pages read through Web-layer clients
  (`IPublicScheduleClient`) inside a Blazor Server circuit. A versioned public API is #5032's subject
  (ADR-0021), scoped to installed third-party apps with per-tenant consent — a different trust model
  from an anonymous visitor on a studio's site.
- **The app is Blazor Server** (ADR-0008). The owner's source brief («BookingWidget v1.0») assumed
  Blazor WASM rendered as a Web Component inside Shadow DOM on the host page.

One fact decides more of this ADR than any of the above, and the brief did not consider it: **a FlowOS
document inside a third-party page has no cookies.** Every FlowOS cookie is `SameSite=Lax`, which a
cross-site frame never sends; and independent of that attribute, Safari blocks third-party cookies
outright and Chrome partitions them. So inside the widget:

- the visitor is **always anonymous** — an existing FlowOS session is invisible;
- **nothing that writes a cookie works** — `/public/book/register` (the "create an account" branch of
  the guest form) signs in with `SignInManager`, and that sign-in would be silently dropped;
- **online payment has no payer** — `IPaymentPayerResolver.ResolveFromActorAsync` needs an actor, and
  the booking page's own spec already records that the cookieless guest branch "never reaches online
  prepay";
- language and theme, both cookie-resolved (`CookieRequestCultureProvider`, `ThemeCookie`), fall to
  their defaults.

What *does* work without a cookie is exactly one path, and it is the right one: the phone-proven guest
booking (#6215, checkbox off) — phone → OTP → unlinked CRM `Client` → `CreateBookingHandler` — which
runs entirely inside the circuit.

## Decision

**The widget is a FlowOS page rendered by FlowOS, on FlowOS's own origin, shown inside an `<iframe>`
that a small loader script creates on the studio's site.** No FlowOS UI code, data call or credential
runs in the host page's origin.

### 1. What renders, and where

- **Loader** — `<script async src="https://<flowos-origin>/embed/v1/booking-door.js">` plus
  `<booking-door studio="<slug>">`. A dependency-free custom element. It renders one thing in the host
  page — the trigger button — and, when the visitor opens it, creates a fixed, full-viewport,
  transparent `<iframe>`. It never fetches data and never draws booking UI.
- **Embed page** — `/embed/s/{Slug}`, an ordinary `[AllowAnonymous]` Blazor Server page with its own
  minimal layout. The sheet (390px) or modal/side panel (1440px), the steps, the errors and the
  «Сервіс тимчасово недоступний» screen are all drawn **inside the frame**. Because the frame covers
  the viewport, sheet and modal need no size negotiation with the host.
- **The frame is created on open, not on page load.** Each open frame is a live circuit on the single
  `web` container (ADR-0008; retained-circuit memory is already a measured constraint, #7242). A
  widget that opened a circuit for every visitor of a studio's home page would spend that memory on
  people who never click.

### 2. Identity of the studio

The `studio` attribute is the studio's **slug** — the public identifier `/s/{Slug}` already uses. No
new token, no `business-id`. Tenant resolution on the embed route is the public pages' own.

### 3. Framing

`SecurityHeadersMiddleware` gains a second path-scoped exception, the same shape as `/telegram-miniapp`:

- only under the `/embed/` prefix: **no `X-Frame-Options`**, and `frame-ancestors` set to the origins
  **that studio has declared** in Settings → Integrations;
- **fail closed**: an unknown slug, a studio with no declared origin, or a studio whose widget is not
  entitled gets `frame-ancestors 'none'` — the page simply does not render in a frame;
- every other route keeps `DENY` + `'none'`, unchanged.

Declared origins are `https://host[:port]` only — no wildcard, no path, no scheme other than `https`
(plus `http://localhost` forms outside Production, for a studio's developer). They are **validated to
that grammar when saved**, because they are interpolated into a response header: an unvalidated value
is a header-injection vector, not merely a bad setting. The rest of the embed route's CSP is the
app-wide policy.

Without a declared-origin allowlist any site could frame a studio's booking flow — clickjacking a
booking, or dressing a phishing page in a real studio's schedule. The cost is one field the studio
fills in once.

### 4. CORS

**None is added, and the global policy is not touched.** The loader is a classic script, which loads
cross-origin without CORS. Everything else is the framed document talking to its own origin.

The one thing the loader must learn from FlowOS before it draws — whether this studio has a widget, and in
which colour — is therefore also served as a **script** (`/embed/v1/door.js?studio=…`), not as JSON: a small
object handed to the loader that asked, with one answer for every reason there is no widget.

### 5. What the frame can and cannot do — the cookieless boundary

| Step | In the frame | Why |
|---|---|---|
| Browse disciplines / teachers / classes | yes | anonymous public reads, same as `/s/{Slug}/classes` |
| Book a class settled at the studio, or free | **yes** — phone → OTP → unlinked `Client` → booking (#6215's cookieless branch) | needs no cookie and no actor |
| Create an account, or sign in | **no** — handed off | the cookie would be dropped |
| Pay online (policy `OnlineRequired`, or the visitor chooses online under `Optional`) | **no** — handed off | no payer actor; and a provider's checkout must not be framed |

**A hand-off opens `/s/{Slug}/book/{SlotId}` as a top-level page in a new tab** — the existing booking
page, first-party, with its full state machine (account, membership cover, trial, pay-timing, hosted
checkout, return). The widget does not reimplement any of it.

The widget must **not** inherit the booking page's recorded gap where a cookieless guest on a priced
class "always collapses to pay-at-studio regardless of the studio's payment-timing policy": under
`OnlineRequired` the frame offers the hand-off and no in-frame confirm. A studio that requires
prepayment keeps requiring it.

Phone verification is never optional (DEC-116/DEC-117); the brief's `requireSmsVerification: false` has no
equivalent.

### 6. Language and theme

Passed as **query parameters** on the frame URL (`lang=uk|en`, `theme=light|dark`), set by the loader
from the element's attributes, with the host page's `<html lang>` as the language default. A culture
provider that reads the parameter applies on the `/embed/` prefix only. No cookie is read or written.

### 7. Host ⇄ frame messaging

`postMessage` only, one direction in v1 (frame → host), a closed vocabulary:

- `ready` — the frame rendered. A frame the browser refused never says it, and fires no error the host page
  can hear, so the loader treats silence past a timeout as "unavailable" and gives the page back;
- `close` — the visitor dismissed the sheet; the loader removes the frame (and with it the circuit);
- `event` — `widget_open`, `service_selected`, `booking_complete`, re-dispatched by the loader as DOM
  `CustomEvent`s (`flowos:widget_open`, …) on the element so the studio's own GTM/Pixel can observe them. **No personal data and
  no internal ids** in any payload — discipline name and slot start at most.

The loader accepts a message only when `event.origin` is the FlowOS origin **and** `event.source` is
its own frame. The frame posts with an explicit `targetOrigin`: the host origin the loader passed as a
parameter, used **only if it is on that studio's declared list** — never `*`.

### 8. Versioning

The **major version is in the path** (`/embed/v1/…`); the contract is the element's attributes, the
message vocabulary and the frame URL shape. Within a major the file may change (fixes ship without
the studio re-pasting anything), so it is served with a short cache lifetime and **without** SRI. A
breaking change is `/embed/v2/`, and `v1` keeps working. The snippet handed to a studio always names a
major.

### 9. Data exposure and limits

- The embed route reads **only through the public clients** the public pages use. A teacher's name
  links nowhere unless their profile is Active; no instructor, client or tenant id leaves the origin.
- **Seats are never cached** — they are read in the circuit at render and re-checked by the domain at
  confirm; `booking.class_is_full` returns the visitor to the class list.
- The embed document sits under the existing `anonymous` rate-limit policy; OTP send/verify and the
  phone-standing lookup keep their own per-IP limiters, which the in-circuit path already spends.

## Considered Options

**(A) Loader + framed FlowOS page — chosen.** Reuses the one rendering model, the one booking path and
the one set of domain refusals the product has. Style isolation is total in both directions. Costs: a
circuit per open widget; no cookie inside the frame, hence the hand-off rows above.

**(B) Blazor WASM Web Component in Shadow DOM (the brief) — rejected.** A second hosting model beside
ADR-0008's, a multi-megabyte runtime downloaded onto someone else's page, and Blazor's renderer
assumptions (document-level event delegation, `<head>` management) fighting a shadow root it does not
own. It also needs everything option C needs — a public cross-origin API — because WASM in the host
origin cannot reach a circuit.

**(C) Hand-written JS widget + public JSON API with CORS — rejected.** It is the brief's
`/api/v1/widgets/*` + `AllowAnyOrigin()`. It builds a second, anonymous public API beside #5032's,
re-implements the booking page's state machine and refusal mapping in a second language, and puts OTP
verification and booking creation behind endpoints any origin may call. Every rule the domain adds
afterwards would have to be remembered twice.

**(D) Link out only (a styled button to `/s/{Slug}/classes`) — rejected as the whole answer.** It is
what a studio can already do, and it is precisely what #5442 was filed against: the visitor leaves the
site. It survives as the **hand-off** for the steps a frame cannot perform.

## Consequences

- **Nobody is signed in inside the frame, but a known phone still books as its account.** The frame
  cannot hold a session, so a returning FlowOS user is never *recognised* on arrival. Once the code
  proves a phone that is keyed to exactly one account, the booking is made for that account's own CRM
  `Client` — membership cover and trial offer applied — without creating a session or writing a cookie
  (owner ruling 6 below). A phone that cannot be tied to one account is handed off, because a code
  cannot choose between two (#5403).
- **Online prepayment always leaves the host site** for one tab. That is the price of not framing a
  payment and of having no third-party cookie; it is not a temporary limitation.
- **A studio must declare its site's origin before the widget renders anywhere.** The settings surface
  must make that the first step, and say why an undeclared site shows nothing.
- **Every open widget is a circuit.** Open-on-click bounds it; the number is still worth measuring
  against #7242's retention figures before a studio with real traffic embeds it.
- **A new tenant-owned setting** holds the declared origins and the colour preset. It implements
  `ITenantOwned`; which module owns it is decided in the settings slice, not here.
- **Live verification needs a genuinely cross-site host page.** `localhost:5000` framing
  `localhost:8080` is cross-origin but *same-site*, so cookies still flow and the test passes for the
  wrong reason; the stand must differ in registrable domain (e.g. `127.0.0.1` vs `localhost`). Staging
  sits behind Cloudflare Access, which a third-party frame cannot pass — the cross-site proof is a
  local one until an un-gated origin exists.
- `SecurityHeadersMiddleware` now needs a per-request studio lookup on one prefix. It must be cached
  and must fail closed on any error.

## Owner rulings (2026-10-10)

The three points this ADR raised as open were ruled on by the owner before acceptance:

1. **Online payment is a hand-off, as §5 states.** A studio with `OnlineRequired` is still offered the
   widget; its paid classes lead to the top-level booking page in a new tab.
2. **Pro gates the embed route.** A non-Pro studio's frame fails closed (§3), and Settings →
   Integrations shows the section with an upgrade prompt.
3. **v1 is the trigger button only.** An inline, always-visible schedule is not built for now — it
   would open a circuit on every page view (§1) — and is a later decision, not a rejected one.

Three further rulings came the same day, on the canon written from this ADR
(`docs/ui/pages/embed/s/[Slug]/spec.md`); they are recorded here because the second changes §5's table:

4. **The studio's colour reaches into the sheet** as the fill of its one confirm key — a named row in
   component-canon §3a.
5. **The studio chooses the order of the first two steps** (discipline first, or teacher first).
6. **A phone keyed to one account books in the frame as that account**, on a proven code and with no
   sign-in. §5's "Create an account, or sign in — handed off" row stands: this is neither. It is a new
   command path with no authenticated actor, and the page slice owns its tests.

## Rollback / Revisit Criteria

- Revisit the hand-off rows if browsers ship a dependable cross-site storage grant for embedded
  first-party flows (Storage Access API with a user gesture is the candidate) — an account or a payer
  inside the frame becomes possible then, not before.
- Revisit option C when #5032's public API exists and covers anonymous schedule reads: a no-circuit
  browse step in the loader's own origin would then cost no second API.
- Revisit open-on-click if measured circuit memory per open widget makes even that too expensive.
- Rollback is removing the `/embed/` branch from `SecurityHeadersMiddleware`: every embed stops
  rendering and nothing else in the app changes, because nothing else was relaxed.

## Related Documents

- #5442, #7229 — epic and Feature
- `docs/ui/pages/s/[Slug]/book/[SlotId]/spec.md` — the booking path and its cookieless guest branch
- ADR-0008 — Blazor Server, single `web` container
- ADR-0021 — public API for third-party apps (not used here)
- `src/Web/FlowOS.Web/Middleware/SecurityHeadersMiddleware.cs` — the framing policy and its one
  existing exception
