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
- data export: **automated assembly and delivery, shipped** — see § Automated Data-Export Delivery below; manual admin fulfilment (#4533) remains the fallback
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

## Automated Data-Export Delivery (Epic #4538 / Feature #4539)

The public copy promises: *"request an export any time, and we deliver it within 30 days"*
(`PublicResource` — `Resources/Localization/PublicResource.resx` / `.uk.resx`). `#2144` shipped the
request record (`PrivacyRequest`, TRC-016, INV-PRIV-001); `#4619` shipped the mechanism that actually
assembles and hands over the dossier, replacing what used to be a purely manual, ops-side fulfilment.

**What happens on a request.** `DataExportRequested` (raised by `PrivacyRequest.Request`) drives a
`DataExportPackage` (`Platform.Domain.Privacy`, `IPlatformOwned` — DEC-011 (only its InstructorAssignment part is DEC-031's), same reasoning as
`PrivacyRequest`: the subject is a person, and the dossier spans every tenant that person takes part
in, so no tenant owns it) through `Building → Built → Delivered`. Assembly reads an **actor-keyed
projection** fed by the transactional outbox (ADR-0015) — not live cross-tenant module queries. That
distinction is load-bearing, not a phrasing choice: querying five modules by `PlatformActorId` at
request time turned out not to be implementable, because only two of the five (CRM, Practitioner) have
any notion of "actor" at all — the rest identify a person only through a chain of module-local ids
(`Booking.ClientId`, `AttendanceRecord.BookingId`, …) that the dependency graph does not let a module
outside CRM resolve. The projection instead lets each event resolve its own personal-data fields
in its own module's tenant scope, once, as it is drained — an ordinary in-scope read, never a
cross-tenant one. The corresponding cost is stated rather than hidden: the outbox only exists from
migration `20260712124900` (2026-07-12) onward, so the projection knows nothing about an aggregate
that has not changed since, and a one-time backfill closes that gap under a controlled migration
context — not a standing query surface.

**The delivery link — 7 days, 5 uses.** Both figures are owner rulings on #4539, held as constants on
`DataExportDeliveryLink` rather than in configuration, so that changing a compliance-relevant window is
a reviewed diff, not a deployment variable. Seven days sits well inside the 30-day public promise,
leaving room for a second attempt if the first is missed; five uses covers a re-download from another
device or after a broken transfer, without the link behaving like a permanent URL — the project's other
expiring credential (`TelegramLinkCode`, 15 minutes) is an interactive pairing code and is not a
precedent for a link opened from a message hours later. `INV-PRIV-003` enforces expiry and exhaustion
**inside the aggregate** (`DataExportDeliveryLink.Consume` / `DataExportPackage.ConsumeLink`), not only
at the download endpoint — ADR-0011 §3's lesson, that an access rule checked only at the edge holds
exactly until a second caller appears.

**The link in the email routes to a landing page, not straight to the archive (#6165).** The notification
still carries `/privacy/export/{packageId}?token=…`, but that first GET no longer touches the aggregate
or the store — it renders a self-redirecting page and defers the actual consuming request to
`/privacy/export/{packageId}/download`. This exists because enterprise mail gateways (Safe Links,
Proofpoint and similar) prefetch every link an HTML email carries to scan it, as a bare GET with no
script execution, before the recipient opens the message; against the old single-hop endpoint that
prefetch silently spent a real one of the five uses — sometimes twice over, since the same tokenised
link appears both as the email's CTA button and, auto-linkified, in its plain-text body — so the
recipient's own first click could already find the link exhausted. A scanner that only fetches and
inspects the landing page's HTML never triggers the redirect script, so it spends nothing; a real
browser executes it immediately, so the person's own experience is unchanged.

**What "delivered" means — the notification was sent, not opened.** `RecordDelivered` (raised as
`DataExportPackageDelivered`, `INV-PRIV-002`: unreachable before `Built`) fires when the notification
transport carrying the link is *accepted*, and that event is what completes the `PrivacyRequest`
(`Complete(resolvedBy: "system:data-export", …)`). Gating completion on the person actually opening the
link was considered and rejected: it would leave every un-clicked request open forever, compounding
into the admin queue and into the reminder sweep below as a stream of reminders about work that is in
fact already finished. The asymmetry this ruling requires is enforced in code: a transport rejection
(`NotificationFailed`, final attempt) calls `DataExportPackage.Fail`, which leaves `PrivacyRequest`
untouched — the manual admin path stays open as the fallback whenever assembly or delivery does not
complete, exactly as it was before #4619 shipped. `DataExportLinkConsumed` is still raised on every
download and still recorded as the access audit trail; it is simply not the completion trigger.

**The in-app card is the handover every account gets; e-mail is the extra (#12191, DEC-432).** The
export-ready message goes on two channels: an in-app card to every account, whatever its key (phone,
Telegram, e-mail), and the letter with the tokenised link only to a **confirmed** address (#12190). An
in-app card has no transport — its row is created already Sent and raises no `NotificationSent` — so the
row being written *is* the acceptance, and `BeginDataExportPackageAssemblyHandler` records the package
delivered as soon as the card is accepted. The ruling above is unchanged: completion still follows a sent
message, never the person opening it. A letter that is later rejected, or that had no address, then lands
`Fail` on a Delivered package, which is a no-op; only where the card's delivery could not be recorded do
the e-mail verdicts still decide. The card opens «Приватність» (`/settings?active=privacy`) and carries
no token, because it is followed through the Blazor router; the file is taken there signed in, at
`GET /me/privacy/export/{packageId}/download` — the requesting actor only (anyone else gets the same flat
404 as a wrong token), inside the link's seven days, with no use budget, since the caller is
authenticated. That download records a delivery only where none was recorded yet.

**The manual admin path is the exception path, not a parallel one.** The operator queue at
`/platform/privacy-requests` (`docs/ui/pages/platform/privacy-requests/spec.md`) is unchanged by
#4619 — it is where a request lands whenever the automated path fails to complete it, and `#4533`'s
invariant (`PrivacyRequest.Complete()` on a `DataExport` request refuses without an
`ArtifactReference`) still governs it. `DataExportPackage` deliberately holds no reference to
`PrivacyRequest`; the two are joined only through outbox events, which is what keeps that fallback
working unchanged regardless of what the automated path does.

**The 30-day promise and the manual fallback.** The automated path is nowhere near the 30-day figure
(a 7-day link window, assembled on request). For a request that falls back to the manual path, nothing
in the code enforces the 30 days as a hard deadline today: the operator queue derives a request's age
from `RequestedAtUtc` at render and marks it overdue past 30 days (`docs/architecture/data-retention.md`
§ The deadline, tracking GDPR Art. 12(3)'s "within one month"), and a six-hourly sweep
(`UnansweredPrivacyRequestSweepWorker`) re-alerts platform admins about requests still open — but an
earlier escalation ahead of the deadline (proposed at day 21, so an alert exists before it is too late
to act on it) is a recorded, agreed design that is **not yet built** (#4621). Until it ships, the
30-day promise on the fallback path is backed by the overdue marker and the reminder sweep, not by a
mechanism that forces resolution before the deadline.

**Retention of the assembled archive is a recorded, accepted gap** — see § Export-archive retention
under *Deferred Controls* below; nothing today deletes the stored bytes once the delivery link expires
or the request completes.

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

### Google Calendar sync — practitioner-initiated only (#4396, Google OAuth verification round 2026-08-29)

**What is sent, by whom, to whom.** A practitioner who connects Google Calendar
(`/practitioner/settings?active=googleCalendar`, `PractitionerGoogleCalendarConnectEndpoints`) grants
the platform exactly the `calendar.events` scope — never the broader `calendar` scope, never any other
Google API. From that point, the platform's own servers (not the browser) call Google's Calendar API
to create/update/remove events mirroring that practitioner's own class schedule, and to read
busy/free time for conflict detection. This is server-to-server, so unlike the Photon case above there
is no `Origin`/IP disclosure to reason about — the recipient is Google alone, receiving only calendar
event data for the one practitioner who opted in.

**Google's own review requires the disclosure to be explicit**, not merely true — Google's OAuth
verification rejected the first submission (2026-08-27/28) for not stating, in the privacy policy
itself, with whom Google user data is shared, how it is protected, and how long it is retained. This
was a documentation gap, not a behavioural one: the code already encrypted tokens at rest
(`DataProtectionCredentialEncryptionService`) and already deleted them on disconnect/GDPR erasure
(`PractitionerIntegration.Revoke` —
`src/Modules/Practitioner/FlowOS.Modules.Practitioner.Domain/Integrations/PractitionerIntegration.cs:153`,
sets `Credential = null` — reached from both the practitioner's own disconnect action and
`PractitionerIntegrationGdprErasureHandler`) — the policy just never said so. (`ExternalAccount` in the
Integrations module models a separate, not-yet-wired tenant-level Google Calendar sync path — its
`ConnectExternalProviderHandler`/`DisconnectExternalProviderHandler` are deliberately unregistered in
DI — and is not what this practitioner-initiated connection uses.)

**Discharged by this entry's own change** — `privacy-policy.en.md`/`.uk.md` now name Google explicitly
as a recipient (limited to calendar event data, never forwarded to any other party), describe the
encryption-at-rest + TLS-in-transit protection applied to stored provider tokens, and state that
disconnecting or deleting the account deletes the tokens immediately. Same reconciliation path as the
Photon entry: editing the Markdown supersedes the published version.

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
   >
   > **A later version ships with its «Що змінилося» (#11337).** Next to the changed text, add
   > `src/Web/FlowOS.Web/Legal/<resource>.<locale>.v<N>.changes.md` for **every** locale of the document
   > (`N` = the number of the version that will be published, the current one plus one; at most 2000
   > characters). Without them the seeder refuses the bump, logs the missing files and leaves the current
   > version in force; a file written for v2 is never read for v3.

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

> **DISCHARGED by #6142 (2026-09-24).** #6142 added `PaymentDetail`'s contact reach — a **second**
> contact surface — which requirement #2 below names explicitly as the trigger: "a second contact
> surface cannot be added without it." `FlowOS.Modules.Compliance` (`ContactDisclosure` aggregate,
> `contact_disclosures` table) is the control this section specified, built to the four rules below
> with no deviation: durable Postgres table, not a log line (rule #1); written inside
> `HostPaymentClient.GetAsync` (the new surface) and `SignUpListClient.GetAsync` (this section's
> original surface, wired in the same change) at the point each resolves a real, non-erased CRM
> client (rule #2); keyed on `(TenantId, ViewerActorId)` + a `(SubjectKind, SubjectId)` pair — never
> the client shown — so client erasure leaves the record intact (rule #3); and never written on a
> `null`/refused read (rule #4). See `docs/ui/components/PaymentDetail/spec.md` → *Behaviour notes*
> for the call sites, and `EmptinessProbeRegistryCoverageTests` for why `ViewerActorId` is excluded
> from the person-reference probe registry (it names the operator who looked, not the client shown —
> same reasoning as `OperatorAuditEntry`).
>
> The description below is kept as the record of what was deferred and why, per this file's own
> convention for a discharged entry (see the Photon geocoding entry above).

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

**Platform-scoped disclosures (DEC-153, #6548).** These four rules bind a *studio* contact read.
A teacher reading a *platform* student's contact through a `TeacherStudentEdge` has no tenant on either
side, so `ContactDisclosure` (tenant-owned) cannot record it. That read is audited on a separate
platform-scoped record (viewer actor + student actor, never the contact value), under the same four
rules; `ContactDisclosure` itself is unchanged.
>
> **The record built by #6561:** `FlowOS.Modules.Compliance` (`PlatformContactDisclosure` aggregate,
> `platform_contact_disclosures` table, schema `compliance`) — `IPlatformOwned`, keyed on
> `ActorId` (viewer) + `StudentActorId`, no `TenantId` column, guarded by
> `PlatformScopeInvariantTests`. Built to the same four rules with no deviation: durable Postgres
> table (rule #1); `Record(viewer, student)` is the only public entry point, with no lesser overload
> a caller could reach on a refused read (rule #4); keyed on the two actors, never the contact value
> (rule #3). **Not yet wired to a read** — #6562 (`StudentDetail` tel/mailto glyphs) is the surface
> that will call `RecordPlatformContactDisclosureHandler` at the point a read actually returns data
> (rule #2); until it lands, this table has a writer nothing calls.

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
