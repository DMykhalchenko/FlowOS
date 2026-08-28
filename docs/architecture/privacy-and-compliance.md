# Privacy and Compliance

Trace ID: TRC-PRIVACY-001

## Data Categories

- personal profile data (client/staff identity and contacts)
- payment-related records (status/amount/reference, no raw card data)
- communication data (notification history)
- operational audit data

## Principles

- data minimization
- purpose limitation
- least privilege access
- secure processing and storage

## GDPR Readiness

- consent handling where required
- data export capability planning
- data deletion/anonymization workflows planning
- retention policies by category
- auditable access/change history

## Rules

- never store raw card data
- never log secrets or sensitive credentials
- avoid exposing personal data beyond required scope

## Ukrainian Market Considerations

- payment and communications patterns aligned to local providers/channels
- legal review for local data handling obligations

## Compliance Controls

- tenant-scoped data access
- security review for sensitive flows
- periodic policy review and update

### Who may amend a legal document

The Privacy Policy and the Terms of Service are **platform-global** (`IPlatformGlobal`, DEC-075): one
instrument serves every tenant and nobody owns it. Amending one therefore requires the
`platform.admin` authorization policy, which admits `PlatformOwner` and `PlatformAdmin` and
deliberately **not** `Host` — a Host runs a studio, and a studio is a tenant, so gating on it would let
one studio publish its own privacy policy over the platform's. Enforced by
`FlowOSAuthorizationPolicies` and asserted in `PlatformAdminPolicyTests`.

The role is granted from configuration (`Platform:Admins`, a list of account emails, read on every
boot by `PlatformAdminSeeder` — outside the migration block, so a restart that applies no migrations
still grants; see `docs/operations/deploy-env-reference.md`). It **grants only, never revokes**:
removing an address does not strip the role, because a config file with no audit trail is the wrong
instrument for taking access away — a typo or an unmounted secret would silently demote every
administrator, and only be discovered by somebody who needed the access. Asserted in
`PlatformAdminSeederTests`, including that a removed address keeps its role.

Of the two roles the policy admits, only `PlatformAdmin` is granted by anything today.
`PlatformOwner` is accepted so that the higher role is not locked out the moment something does grant
it — but nothing does, so it currently names a capability no account holds. Stated here rather than
left for a reader to discover by finding the constant unreferenced.

A published version is immutable, so an amendment is a **new version** that supersedes the current
one; the superseded text stays readable for as long as any consent record points at it (#3567).

## Third-Party Data Recipients

A recipient listed here receives personal data **from the end user's own browser**, not from our
servers, which is the case that is easiest to create without noticing: no key, no contract, no
outbound call in our code to point at. Each entry names what is sent, who receives it, and the
owner decision that put it there. Adding a recipient to this table is part of shipping it, not a
follow-up.

### Address suggestions — Photon on komoot's public instance (#3529/#3533, owner ruling Danylo 2026-08-02)

> **RESOLVED at the source by #3537 (2026-08-02).** The browser no longer calls a geocoder at all: it
> calls our own `/geo/suggest`, and we call Photon server-side. **All three disclosed items are gone in
> one move** — the end user's IP, our `Origin`, and the browser-to-komoot connection itself. The Photon
> host was **removed** from the CSP `connect-src` rather than left unused, so a stray client-side call
> would now fail loudly instead of quietly succeeding.
>
> What still leaves our infrastructure is the **address text**, now sent by **us**, from one server
> address, with repeats served from a 6-hour cache — so a query typed twice is disclosed once. komoot
> can no longer associate a query with an end user, because it never sees one.
>
> Verified live, not from the diff: typing into the real settings field produced **0** requests to any
> geocoder, **2** to `/geo/suggest`, **5** menu rows of real data and **0** CSP violations. The last two
> are the control — a silently broken autocomplete would also produce zero geocoder requests.
>
> **WHO may query it widened in #4081, and what is disclosed did not.** The proxy was authenticated *and*
> tenant-scoped, described here and in the endpoint as "a studio owner editing their own settings". Two
> tasks later that was false in both directions: #3886 gave a practitioner the same field, and #4081 gave
> it to a **student**, who holds no tenant claim and was refused — the browser followed the `Forbid`
> redirect and parsed a sign-in page as a suggestion list, so the menu was permanently empty in a way
> indistinguishable from "no matches". The gate is now authentication + the per-user rate limit, which is
> what the abuse control always actually was (`SecurityExtensions.cs` partitions `geo-suggest` per user,
> **deliberately not per tenant**, #3537). Nothing about the disclosure changes: the same address text,
> from the same one server address, to the same recipient, behind the same cache. What changes is which
> of our own signed-in people may cause one — and a person editing their own city is the case this
> proxy was built to serve.
>
> The description below is kept as the record of what was disclosed and why the decision was accepted at
> the time. It is **history now, not current behaviour** — read it for the reasoning, not for what the
> product does.

**What is sent, by whom, to whom.** When a studio owner types into the address field in
`/admin/settings?active=studio`, the **browser** fetches `https://photon.komoot.io/api?q=…`
directly (`wwwroot/js/photon-autocomplete.js`). komoot therefore receives three things, not two:
the **partial address text** (debounced at 300 ms, from 3 characters — so several partial forms per
completed address), the **user's IP address**, and — the one easiest to miss — **our own origin**,
because a `fetch` in `cors` mode always sends an `Origin` header naming the requesting host.

That third item is what makes the first two identifying rather than anonymous. An IP paired with an
address is a stranger typing something; an IP paired with an address *and* `Origin: <our host>` says
this person administers a studio on FlowOS, because the only surface that issues this request is
studio settings. The correlation, not any single field, is the disclosure.

**It is not fixable from the client, and this was measured rather than reasoned.** `credentials:
'omit'` is set, and `referrerPolicy: 'no-referrer'` was added on review — but reading the actual wire
headers over CDP on the real settings page, with and without that line, showed `Origin: <our host>`
sent identically both times and no `Referer` in either. The missing `Referer` is not that option's
doing: `SecurityHeadersMiddleware` sets **`Referrer-Policy: no-referrer` for the whole site**, which
is the actual control — so *that* line is where a one-character edit would silently widen what
komoot receives, and it would not show up anywhere near the geocoder code. No client-side fetch
option removes `Origin`;
`mode: 'no-cors'` would, at the price of an opaque response the feature cannot read. So the header
stays until the call stops leaving the browser at all. The call does not pass through us, so we can
neither mask any of the three nor see the request.

**Decision: keep it as the production default, and disclose it.** Photon is keyless, which is what
makes address suggestions work out of the box, and it is a plain `fetch` against a JSON endpoint —
`connect-src` only, `script-src` stays closed. That is strictly narrower than the Google path
(#3519), where a Google-served script executes in our origin. The data disclosed is an address the
owner is publishing anyway, plus an IP and our origin — the address is public by intention, the
other two are not, and the ruling accepts that pairing for now on the explicit understanding that
#3537 ends it.

**What this obliges:**

1. The privacy policy must state that third-party geocoding is used and **name the recipient**
   (komoot GmbH, `photon.komoot.io`) — legal copy is tenant/platform content, not hard-coded in
   components (`docs/ui/blueprints/privacy-consent-legal-ux.md`), so it is written where that copy
   lives and this entry is what it must say.

   > **DISCHARGED by #3540 (2026-08-03).** The surface now exists: `/privacy` and `/terms` are served
   > from `LegalDocument` records (ContentHub), and the published Privacy Policy carries this
   > disclosure — that address text is sent **from our servers** to a third-party geocoding service to
   > turn it into coordinates, and that the browser therefore discloses neither the reader's IP nor our
   > origin (the post-#3537 shape, not the retired browser-side one). The policy states the current
   > behaviour; this entry keeps the history and the reasoning.
   >
   > **What this obligation becomes now that it has somewhere to live:** a change to what leaves our
   > infrastructure updates the published policy *in the same change*, the same way this table is
   > updated in the same change. The seeder reconciles — editing `src/Web/FlowOS.Web/Legal/*.md`
   > supersedes the current version and publishes the next one — so there is a working path to amend
   > it, which is what makes "update the policy too" a real instruction rather than a wish.

   The original wording is kept below because it names the failure mode precisely: *"this entry is not
   a summary of published copy — it is where the obligation waits until there is copy to put it in, and
   whoever ships that surface takes this text with them. An obligation recorded with nowhere to be
   published is a deferral, and a deferral without a ticket is one nobody announced."* It waited from
   #3533 to #3540 with a ticket, which is the only reason it was found rather than forgotten.
2. The two alternatives stay one config key away and neither needs code: `Geo:Photon:BaseUrl` points
   at a self-hosted Photon, `Geo:SuggestionProvider=google` switches providers where a key exists.
3. ~~**Proxying the call through our backend removes this entry's subject entirely**~~ — **DONE (#3537).**
   The browser
   calls us, we call the geocoder, and neither the end user's IP nor the correlating `Origin` is
   ever disclosed. It also buys caching of repeated queries, abuse rate-limiting, and provider swaps
   without touching the client, turning komoot's fair-use limit into a quota we control. Tracked as
   **#3537**. Note this is the *only* remedy for the origin half: unlike the IP, no header setting
   reduces it, so #3537 is not merely the tidier option here — it is the whole fix.
4. **`Referrer-Policy: no-referrer` in `SecurityHeadersMiddleware` is a control over this entry**, and
   nothing near the geocoder says so. Relaxing it site-wide — a plausible thing to do for an unrelated
   reason — starts sending a `Referer` to komoot on every keystroke batch, widening this disclosure
   without touching any file this entry names. Change it and update this section in the same commit.
   The `referrerPolicy: 'no-referrer'` on the fetch itself is a local pin behind that header, not a
   second control and not the reason our host is or is not disclosed; the comment beside it says so,
   because citing it as protection is the easy mistake.

**When this must be revisited** — any of these changes what is disclosed, and the entry is updated
*with* the change: suggestions reaching a surface used by **clients** rather than studio owners
(this table's subject is currently the owner alone); sending anything beyond the typed address (a
`lang`, a session id, a viewport bias derived from the user's location); or a second keyless
third-party service adopted the same way.

## Deferred Controls — decided, not yet required

A control listed here is one whose absence is a **deliberate decision with a stated trigger**, not
an oversight. It is recorded so that the next person widening the surface it guards meets the
obligation before shipping, and so the decision can be revisited when the trigger fires — the
difference between "we chose not to yet, and here is when we must" and a silent gap.

### Contact-disclosure audit (#3128, owner ruling Danylo 2026-07-20)

**What it would audit.** #3111 shipped the first FlowOS surface that shows a client's **phone and
email** to another person — the «Хто записався» step (`SignUpListClient.GetAsync`,
`docs/ui/components/EventDetail/spec.md`). Nothing records that a disclosure happened: who opened a
class's contact list, when, for which class.

**Why not now.** Today's exposure is narrow and bounded — the **host of the tenant with an active
Host facet**, and the **class's own instructor for that class only**. Per-class, no export, no bulk
operation, no cross-slot surface; a viewer sees one class's roster at a time and must already hold
standing over that class. `auditable access/change history` sits under *GDPR Readiness* above, not
under shipped Compliance Controls, so this is the first real instance of that gap rather than a
deviation from an existing control.

**When it becomes required** — any one of these landing turns per-class standing into something
broader, or moves the data off-surface, and the audit ships *with* that change, not after:

- an **export** — a screen you read and a file that leaves the building are different privacy
  postures;
- the **Telegram mini-app**, or any client-side surface reaching the same contacts;
- a **cross-slot "who to call today"** view — this turns per-class standing into a studio-wide
  address book;
- **widening visibility** beyond host-of-tenant and instructor-of-this-class.

**What the control must be, when built** (so the trigger's implementer does not re-derive it):

1. **Durable and queryable, not a log line.** A Serilog entry nobody retains and nobody queries is a
   mechanism that looks like an audit and is not one. → a table (`actor`, `tenant`, `slot`,
   `disclosed_at`), queryable.
2. **Written by the read that returns the data** (`SignUpListClient.GetAsync`, and any future contact
   surface), so a second contact surface cannot be added without it — the write lives at the point of
   disclosure, never at key-render time.
3. **Survives client erasure.** The record keys on the **viewer** (actor) + slot + tenant, never on
   the client whose contacts were shown, so erasing the subject leaves the fact of the disclosure
   intact. It is an audit of *access*, not of client data.
4. **A refusal is not a disclosure.** `GetAsync` returns `null` for a viewer without standing and
   shows nothing; no row is written on that path. The write goes only where data is actually returned.

### Export-archive retention (#4617, deferred by the design pass on #4539 — now tracked as #4666)

**What it would collect.** An assembled data-export package is a **complete personal dossier**, and
#4617 stores it under an opaque key behind `IPrivacyExportStore` — a private R2 bucket in production,
the filesystem adapter in development. The delivery link expires after seven days and is spent after
five uses (owner ruling, #4539), but **nothing deletes the bytes when it does**. Nothing enumerates
them either: `IPrivacyExportStore` has put, get and delete and deliberately no listing operation, so
an adapter cannot be asked to walk every stored dossier. That is also what makes a sweep something
that has to be built rather than scripted — the keys live in `platform.data_export_packages`, and a
collector reads them from there.

**Why not now.** The same accepted-gap shape ADR-0011 records for `MediaAsset`, and one export
outliving its link is a smaller exposure than the alternative failure: a collector that deletes a
live package's archive turns a working link into a 404 with no way to tell the person why. The
package row already carries what a collector needs — `built_at_utc`, and the link's expiry.

**#4619 moved the first of these triggers from "some day" to "the next request".** The automated path
is live: `DataExportRequested` now assembles a dossier, stores it, and hands over a link, so the store
stops being empty the first time a real person asks. The gap below is no longer a deferred design
question about a feature that does not run — it is a control owed on a mechanism that does.

**When it becomes required** — any one of these:

- the **first production export is assembled** — reached by #4619, on the first live request;
- a **retention period** is stated to users anywhere in the public copy — a promise to delete is a
  control, not a sentence;
- an **Art. 17 erasure** lands for an actor who has an export on file: the dossier is a second copy
  of exactly the data being erased, and the erasure is incomplete while it exists. This is the one
  that makes the gap a defect rather than a cost.

**What the control must be, when built (#4666):** a sweep over `platform.data_export_packages` deleting the
archive for every package whose link has expired, and clearing `artifact_ref` in the same
transaction — so the row survives as the audit trail of a request that was answered, while the bytes
do not. Deleting the row instead would erase the evidence that the obligation was met.
