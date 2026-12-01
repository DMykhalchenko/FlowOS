# Login credentials

Moved out of SKILL.md (#10046) — unchanged. EVERY account here is LOCAL; none is guaranteed on staging.


> **EVERY ACCOUNT ON THIS PAGE IS LOCAL. None of them is GUARANTEED on staging (#3667).** They are written
> by `FLOWOS_SEED_PROFILE=demo` against a **local dev server**; staging's env currently reads
> `FLOWOS_SEED_PROFILE=reference` (re-verified live on `ssh flowos`, `podman exec flowos_web_1 printenv`,
> 2026-09-17), whose *create-once* seed only ever provisions the reference studio («Синтез») and the #3667
> stand. **But `platform.tenants` on staging held 21 rows, not 2, on that same date** — ten `demo-sN`
> tenants plus `demo-flow-kyiv`/`demo-lotus-dnipro`/`demo-prana-lviv`/`demo-sunrise-odesa`/`demo-studio`
> (all `DemoStudentFirstContactScenario`/`DemoStudiosWithScheduleScenario` output — i.e. the **demo**
> profile), and three manually-registered studios (`qa-test-studio-zenbook`, `симба`, `синтез-йога`) that
> no seed scenario names at all. Read together: the `demo` profile ran against staging at least once in
> the past, its scenarios are (mostly) create-once so nothing since has removed what it wrote, and switching
> the env var back to `reference` stopped new demo tenants from appearing without touching the old ones.
> **Do not treat a `demo-*` tenant's presence on staging as a guarantee** — a fresh stand (after a DB reset,
> a new environment) will not have them, only «Синтез» + `demo-stand`. `AspNetUsers LIKE '%demo.flowos.ua'`
> was `0` when first measured (2026-08-06, #3667) specifically because that sweep predates whichever run
> seeded the seventeen `demo-*` tenants above — re-run the count rather than trusting either snapshot.
>
> **Signing in WITHOUT a password or a hand-copied cookie (#10061).** `scripts/tooling/stand-session.ps1 -BaseUrl <url> -Email <seeded account>` mints a token for that one account (15 minutes, the server refuses more than an hour), posts it to `/account/stand-session` and prints `--cookie=<name>=<value>` for `cdpshot.js` (pass `''` `''` for email and password). The token is an HMAC over `email|expiry` made with a secret read from `$FLOWOS_STAND_SECRET` or `~/.flowos/stand-secret`; the secret is never printed and is not in any tracked file. **Where it exists:** only where `VerificationStand__Enabled=true` and `VerificationStand__Secret` (32+ characters) are set — a staging/local environment setting that is the owner's to make; everywhere else the route answers 404, and `Enabled` in Production aborts the boot. **What it reaches:** only seeded accounts (`@vstand.flowos.ua`, `@demo.flowos.ua`) — a real person's address is refused whatever the signature says. Measured locally: with the cookie `/me/feedback` answers 200, without it a redirect to sign-in; a wrong secret, a real address and a server without the flag each answer 404.
>
> **A signed-out phone flow without a phone (#10061).** With the same flag on, the SMS sender is wrapped: a synthetic `+999…` number (an unassigned E.164 code, nobody's) is not sent to the provider — which would refuse it — but kept, and `stand-session.ps1 -BaseUrl <url> -Phone +999…` prints the text the stand "sent" (the code), through `/account/stand-session/phone-code` with a token signed over `phone:<number>|<expiry>` — a different payload from the sign-in token, so neither opens the other. A real number is never held back (it goes to the provider untouched) and the read answers 404 for it. With the flag on, the SMS channel also reads as configured when no provider key is set; a real number then fails at the send. Measured locally: the code was absent before the door sent one (404), present after (`FlowOS: <code> — код підтвердження…`), 404 for `+380…`.

> **Accounts with NO password and NO phone — the sign-in-ways guard (#11879, #7538).** `vstand.lastway@vstand.flowos.ua` holds a Google login only; `vstand.twoways@vstand.flowos.ua` holds Google and Facebook. Neither has a phone or a password, so they are not in the generated table below (it lists accounts that sign in by password) and are reached only by `stand-session.ps1 -Email …`. On «Способи входу» (`/settings?active=security`): a real click on «Прибрати» at the last way answers «Неможливо відв’язати — це ваш єдиний спосіб входу.» (`?error=last_credential`) and the way stays; on `vstand.twoways` «Прибрати» at Facebook removes it first (read it back after a reload), then Google is the last way. Walked on staging 2026-11-30; `vstand.twoways` loses its Facebook login by that walk — a reset of the state `stand-verification` brings it back. Source: the `verification-stand-extras` row of `docs/process/test-data-and-environments.md`.
>
> **On staging since 2026-11-10 (#10061), and how it was driven.** The route is on in staging's web container (`VerificationStand__Enabled` / `__Secret`, written from the ops store — flowos-ops#2714). Staging's public host sits behind Cloudflare Access, so a session on a host with `ssh flowos` reaches the web container directly instead: `ssh -f -N -o ExitOnForwardFailure=yes -L 127.0.0.1:18080:127.0.0.1:8080 flowos` (loopback only — never bind it to the LAN), then sign in against `http://127.0.0.1:18080` (a `fetch` of `/account/stand-session` from a page of that origin, with an absolute URL, `credentials: 'include'`, sets the cookie in the browser pane). Measured through it, with `stand.student`, the `vstand.*` teachers and `solo.teacher`; the boards were served with `python3 -m http.server --bind 127.0.0.1` from `docs/ui/redesign/canvas` and measured by computed style in the same browser. Close the tunnel and the server when done (`kill` the pid that owns the port — `pkill -f` kills its own shell).
>
> **Without the tunnel: a Cloudflare Access service token (#10079).** Staging's public host is behind Access, so a browser container cannot open it and the loopback tunnel above is out of its reach (it listens on 127.0.0.1 only, on purpose). A **service token** is the Access mechanism for a machine: two headers, `CF-Access-Client-Id` and `CF-Access-Client-Secret`, that pass the Access gate without a person's login. The scripts already use it when it is there:
>
> - **Once, by the owner (Cloudflare Zero Trust):** Access → Service Auth → *Create Service Token* (a name like `flowos-agent-verify`, a one-year lifetime); then add a policy with the action **Service Auth** and *Include → Service Token* to the **staging application only** — never to prod's. Put the id and the secret on the first two lines of `~/.flowos/cf-access` (or as `CF-Access-Client-Id=…` / `CF-Access-Client-Secret=…` lines — every script reads both shapes, #10239) on each agent host (`chmod 600`), or in `$FLOWOS_CF_ACCESS_ID` / `$FLOWOS_CF_ACCESS_SECRET`. Revoke by deleting the token in the dashboard; the file is never committed.
> - **Then nothing else:** `scripts/tooling/stand-session.ps1 -BaseUrl https://<staging-url> -Email <seeded account>` adds the headers to its calls. `_harness.js` / `cdpshot.js` spend the token **in Node**: one request with the two headers makes Access answer with a `CF_Authorization` cookie (about a day), and that cookie — not the secret — is put in the browser for the staging host, so the secret never reaches the browser or any host the page loads. They say `cloudflare access: service token on for <origin>` when it works and **throw** when a token is there but Access refuses it (a silent fall-through would photograph the Access login page). `clearCookies` puts the cookie back after it wipes the profile, so `--public` (anonymous to the APP) still passes the gate. https only: an `http://` base, a loopback address or a missing token run exactly as before. (The first version added the headers by Fetch interception with a URL pattern; the pinned headless-shell did not pause the navigation request at all — measured 2026-11-11 — so it was replaced.)
> - **What it reaches:** the staging gate only; the stand's own rules (seeded accounts, `VerificationStand__Enabled`, no prod) are unchanged, and prod has its own Access application the token is not on.
>
> **Traps met while doing it:**
> - **The guest phone field is pre-filled with `+380` on focus** (`phone-format.js`); typing `+999…` after it gives `+380999…`. Select the field's content first (`ctrl+a`), then type. Taking the wrong result for a limit of the stand cost a wrong claim on #10039.
> - **`/events/{SlotId}/book` is the venueless page** (`VenuelessBookingPage`): a slot with a hall answers «Подію не знайдено.». Use a slot with `hall_id` null (the `demo-solo-teacher` seed).
> - **A Blazor row is a `li` with a `button` inside** — click the button (`button.cl-main` on collaborations), not the `ul` or `li`, or nothing opens.
> - **The feedback page's blocks depend on its query** (`screen`, `space`, `spaceName`; Telegram only with a binding), so a direct `/me/feedback` is not the board's state; the sent screen can be rendered with `?done=1&n=…` without submitting.
> - **The cleanup tool does not remove what a verification pass creates through the product** — a guest booking makes an account and a booking outside `vstand`; remove those by hand, on the owner's word.
>
> **The sign-in door, as the helper drives it (flowos-ops#3185).** `/account/sign-in` shows the phone number first. Email and password are not on the door: from 768px a row «Продовжити з email» opens the email sheet, below it «Інші способи» opens a sheet whose email row opens it. `fillAndSubmitLogin` (`scripts/_cdp.js`) takes whichever is visible, at 390 and at 1440, and throws — never returns — when it cannot reach the form or the door is still there after submitting.
>
> **What the stand GUARANTEES** is its own demo tenant (`/s/demo-stand`), deliberately not «Синтез»,
> carrying upcoming **paid**, booking-open classes that are topped up from *today* on every boot rather
> than seeded once, so the stand cannot age out from under a walk-through:
>
> | Setting | Value |
> |---|---|
> | Host | `stand.host@demo.flowos.ua` |
> | Student (throwaway) | `stand.student@demo.flowos.ua` |
> | Payer (throwaway, no membership, not the instructor) | `stand.payer@demo.flowos.ua` |
> | Password (all three) | `Demo!Stand#2026` |
>
> **Use `stand.payer` for the real pay-online checkout, not the other two.** Manual payments QA
> (2026-09-17, #5849) found neither guaranteed account above can reach it: `stand.student` had picked up
> an active membership through an earlier walkthrough (see the drift warning right below) and every
> priced class now auto-resolves to "your membership covers this"; `stand.host` IS the seeded instructor
> for every class on the stand and is correctly refused ("Ви ведете це заняття, тож не можете
> записатися на нього"). `stand.payer` is topped up unconditionally (`DemoBookableStandScenario`,
> `TopUpPayerAsync`) with no membership and no instructor/practitioner link, specifically so it stays
> usable for this.
>
> **`stand.student` is NOT guaranteed to stay a pure student.** `DemoBookableStandScenario` creates it as a
> platform user with no role and no studio, and that half is create-once — but it is a real, signable-in
> account, and manual staging walkthroughs have driven it through the "create your own studio" flow at
> least once: measured 2026-09-17, it held `Host`+`Teacher` roles and owned a second tenant
> (`stand-student`, `af08595c…`) created outside any seed scenario, which is also how it collected the
> self-collaboration rows #5744 found and this task (#5796) deleted. The seed does not and cannot undo a
> role or a tenant granted through the running app. **Query the account's roles before relying on
> "student-only" behavior** (`AspNetUserRoles` joined on its `AspNetUsers.Id`) rather than assuming the
> table above still describes it.
>
> «Синтез» itself still carries **no seeded schedule** — that is #3356's ruling, not an omission: its owner
> authors it, or we never learn whether she can.

Default dev seed (from `DevAdminSeeder.cs`, overridable via `appsettings`) — **local only**, as above:

| Setting | Value |
|---------|-------|
| Email | `dev-owner@flowos.local` |
| Password | `DevOwner!2026` |
| Role | `Host` (studio owner) |

> **Note**: `dev-owner@flowos.local` has no tenant/studio until the seeder runs or you register at `/account/register`. Admin UI (`/admin/*`) gates out without a tenant — use `/me/feed` to land in the student space.

## The demo accounts (generated)

Every row is LOCAL (the demo seed profile). `?` means no seed file names the account — read that as a finding.

<!-- accounts:begin (generated by scripts/accounts.js — do not edit by hand) -->
| Email | Password | Roles | Seeded by |
|---|---|---|---|
| `collab.active@demo.flowos.ua` | `Demo!People#2026` | Teacher | DemoCollaborationScenario |
| `collab.ended@demo.flowos.ua` | `Demo!People#2026` | Teacher | DemoCollaborationScenario |
| `collab.host@demo.flowos.ua` | `Demo!People#2026` | Host,Teacher | DemoCollaborationScenario |
| `collab.invited@demo.flowos.ua` | `Demo!People#2026` | Teacher | DemoCollaborationScenario |
| `collab.requested@demo.flowos.ua` | `Demo!People#2026` | Teacher | DemoCollaborationScenario |
| `crm.host@demo.flowos.ua` | `Demo!People#2026` | Host,Teacher | DemoStudioClientsScenario |
| `crm.unlimited@demo.flowos.ua` | `Demo!People#2026` | — | DemoStudioClientsScenario |
| `flow.kyiv@demo.flowos.ua` | `Demo!Studio#2026` | Host,Teacher | DemoStudiosWithScheduleScenario |
| `hoteling.host@demo.flowos.ua` | `Demo!People#2026` | Host,Teacher | DemoHotelingScenario |
| `interest.acknowledged@demo.flowos.ua` | `Demo!People#2026` | — | DemoTeacherStudentsScenario |
| `interest.declined@demo.flowos.ua` | `Demo!People#2026` | — | DemoTeacherStudentsScenario |
| `interest.open@demo.flowos.ua` | `Demo!People#2026` | — | DemoTeacherStudentsScenario |
| `interest.withdrawn@demo.flowos.ua` | `Demo!People#2026` | — | DemoTeacherStudentsScenario |
| `invite.accepted@demo.flowos.ua` | `Demo!People#2026` | — | DemoTeacherStudentsScenario |
| `lotus.dnipro@demo.flowos.ua` | `Demo!Studio#2026` | Host,Teacher | DemoStudiosWithScheduleScenario |
| `plans.finished@demo.flowos.ua` | `Demo!People#2026` | — | DemoLearningPlansScenario |
| `plans.host@demo.flowos.ua` | `Demo!People#2026` | Host,Teacher | DemoLearningPlansScenario |
| `plans.progress@demo.flowos.ua` | `Demo!People#2026` | — | DemoLearningPlansScenario |
| `plans.withdrawn@demo.flowos.ua` | `Demo!People#2026` | — | DemoLearningPlansScenario |
| `prana.lviv@demo.flowos.ua` | `Demo!Studio#2026` | Host,Teacher | DemoStudiosWithScheduleScenario |
| `renter.active@demo.flowos.ua` | `Demo!People#2026` | Teacher | DemoHotelingScenario |
| `renter.ended@demo.flowos.ua` | `Demo!People#2026` | Teacher | DemoHotelingScenario |
| `renter.proposed@demo.flowos.ua` | `Demo!People#2026` | Teacher | DemoHotelingScenario |
| `s1.student@demo.flowos.ua` | `Demo!S1#2026` | — | DemoStudentFirstContactScenario |
| `s1.teacher@demo.flowos.ua` | `Demo!S1#2026` | Teacher | DemoStudentFirstContactScenario |
| `s10.host@demo.flowos.ua` | `Demo!S10#2026` | Host,Teacher | DemoTrialClassScenario |
| `s10.student.newcomer@demo.flowos.ua` | `Demo!S10#2026` | — | DemoTrialClassScenario |
| `s10.student.returning@demo.flowos.ua` | `Demo!S10#2026` | — | DemoTrialClassScenario |
| `s2.student@demo.flowos.ua` | `Demo!S2#2026` | — | DemoStudentFirstBookingScenario |
| `s2.teacher@demo.flowos.ua` | `Demo!S2#2026` | Teacher | DemoStudentFirstBookingScenario |
| `s3.student@demo.flowos.ua` | `Demo!S3#2026` | — | DemoStudentReturningScenario |
| `s3.teacher@demo.flowos.ua` | `Demo!S3#2026` | Teacher | DemoStudentReturningScenario |
| `s4.teacher@demo.flowos.ua` | `Demo!S4#2026` | Teacher | DemoTeacherActivationScenario |
| `s5.host@demo.flowos.ua` | `Demo!S5#2026` | Host | DemoTeacherRegularCycleScenario |
| `s5.student1@demo.flowos.ua` | `Demo!S5#2026` | — | DemoTeacherRegularCycleScenario |
| `s5.student2@demo.flowos.ua` | `Demo!S5#2026` | — | DemoTeacherRegularCycleScenario |
| `s5.teacher@demo.flowos.ua` | `Demo!S5#2026` | Teacher | DemoTeacherRegularCycleScenario |
| `s6.teacher@demo.flowos.ua` | `Demo!S6#2026` | Teacher | DemoTeacherPreHostScenario |
| `s7.host@demo.flowos.ua` | `Demo!S7#2026` | Host,Teacher | DemoHostActivationScenario |
| `s8.host@demo.flowos.ua` | `Demo!S8#2026` | Host,Teacher | DemoHostFillingScenario |
| `s8.practitioner@demo.flowos.ua` | `Demo!S8#2026` | Teacher | DemoHostFillingScenario |
| `s8.student1@demo.flowos.ua` | `Demo!S8#2026` | — | DemoHostFillingScenario |
| `s8.student2@demo.flowos.ua` | `Demo!S8#2026` | — | DemoHostFillingScenario |
| `s8.student3@demo.flowos.ua` | `Demo!S8#2026` | — | DemoHostFillingScenario |
| `s9.host@demo.flowos.ua` | `Demo!S9#2026` | Host,Teacher | DemoMembershipConsumptionScenario |
| `s9.student.dropin@demo.flowos.ua` | `Demo!S9#2026` | — | DemoMembershipConsumptionScenario |
| `s9.student.member@demo.flowos.ua` | `Demo!S9#2026` | — | DemoMembershipConsumptionScenario |
| `s9.teacher@demo.flowos.ua` | `Demo!S9#2026` | Teacher | DemoMembershipConsumptionScenario |
| `solo.new@demo.flowos.ua` | `Demo!People#2026` | — | DemoSoloTeacherScenario |
| `solo.progress@demo.flowos.ua` | `Demo!People#2026` | — | DemoSoloTeacherScenario |
| `solo.teacher@demo.flowos.ua` | `Demo!People#2026` | Teacher | DemoSoloTeacherScenario |
| `stand.host@demo.flowos.ua` | `Demo!Stand#2026` | Host,Student,Teacher | DemoBookableStandScenario |
| `stand.payer@demo.flowos.ua` | `Demo!Stand#2026` | — | DemoBookableStandScenario |
| `stand.student@demo.flowos.ua` | `Demo!Stand#2026` | — | DemoBookableStandScenario |
| `sunrise.odesa@demo.flowos.ua` | `Demo!Studio#2026` | Host,Teacher | DemoStudiosWithScheduleScenario |
| `vstand.active@vstand.flowos.ua` | `Demo!People#2026` | Teacher | VerificationStandScenario |
| `vstand.crowd1@vstand.flowos.ua` | `Demo!People#2026` | — | VerificationStandStatesScenario |
| `vstand.crowd2@vstand.flowos.ua` | `Demo!People#2026` | — | VerificationStandStatesScenario |
| `vstand.crowd3@vstand.flowos.ua` | `Demo!People#2026` | — | VerificationStandStatesScenario |
| `vstand.empty@vstand.flowos.ua` | `Demo!People#2026` | Teacher | VerificationStandExtrasScenario |
| `vstand.ended@vstand.flowos.ua` | `Demo!People#2026` | Teacher | VerificationStandScenario |
| `vstand.host@vstand.flowos.ua` | `Demo!People#2026` | Host,Teacher | VerificationStandScenario |
| `vstand.invited@vstand.flowos.ua` | `Demo!People#2026` | Teacher | VerificationStandScenario |
| `vstand.paused-by-studio@vstand.flowos.ua` | `Demo!People#2026` | Teacher | VerificationStandScenario |
| `vstand.paused-by-teacher@vstand.flowos.ua` | `Demo!People#2026` | Teacher | VerificationStandScenario |
| `vstand.renter@vstand.flowos.ua` | `Demo!People#2026` | Teacher | VerificationStandStatesScenario |
| `vstand.requested@vstand.flowos.ua` | `Demo!People#2026` | Teacher | VerificationStandScenario |
| `vstand.solo@vstand.flowos.ua` | `Demo!People#2026` | Teacher | VerificationStandExtrasScenario |
| `vstand.student@vstand.flowos.ua` | `Demo!People#2026` | — | VerificationStandStatesScenario |
<!-- accounts:end -->

## The stand's states — which account sees which (#10125, `VerificationStandStatesScenario`)

One idempotent scenario (`verification-stand-states`, in the `demo`, `dev-rich` and `reference` profiles, after `verification-stand-classes`) makes each state **once**, dated in days from today in studio time; a run on a later day tops up what has aged out, a run on the same day changes nothing. Marker: the slug `vstand` and the e-mail domain `@vstand.flowos.ua`, so a reset of the state `stand-verification` archives it. Password of every account: `Demo!People#2026`.

| State | Account | Where | What to find |
|---|---|---|---|
| 3 a student with bookings | `vstand.student@vstand.flowos.ua` | `/me/feed` («Актуальне»), `/me/event/{SlotId}` | «завтра» (day +1), «оплачено» (+3, a recorded cash payment), «не оплачено» (+4, «Оплатіть · 300 ₴» and the dock key «Оплатити»), «у черзі · 1» (+5, a class of one seat taken by `vstand.filler`) |
| 5 a class with a hall AND a named teacher | `vstand.student@…` (any signed-in account) | `/me/event/{SlotId}` of «Хатха · зал і ведуча · перевірка» (+2) | the date line ends «· Зал «Верифікація»», the person row «Ірина Верифікаційна · веде заняття» (a StudioInstructor of its own), the studio row «Verification Stand» |
| 6 a provider the pay key can use | the same student | the unpaid class above | the studio's timing policy is `Optional`, the provider is LiqPay with a key that is NOT a placeholder (a placeholder connection is ignored by the pay flow). **The pay key is visible, not completable — LiqPay refuses the key. Do not click it on staging.** |
| 1 messages from another person | `vstand.student@…` | `/me/messages` | one conversation with the teacher `vstand.active` (a person-to-person edge is made for it), three messages from them, preview of the last, unread badge «3» (and «1» on the envelope) |
| 2 typed rows of «Події» | `vstand.host@vstand.flowos.ua` | `/me/notifications`, `/me/feed` | «Надійшла оплата за ваше заняття» (the host's notice of the cash payment of state 3 — **the product's wording, not the board's «<ім'я> оплатила»**), and the class «Хатха · відмітьте · перевірка» that ended an hour before the seed: an occurrence opened and not sealed → «Потребує дії» with the key «Відмітити». On a server with no mail the e-mail copies read «Не доставлено через Email» (the InboxDelivery state). |
| 4 a class moved after an alarm | `vstand.host@…` (answers it), `vstand.student@…` (is booked on it) | `/me/feed`, `/me/notifications` | «Хатха · перенесено · перевірка» (+6 days, 14:00) in status MovedPending: «Обрати новий час» for the host, «перенесено» on the student's row. Not resolved on purpose — `ChooseNewTime` is the act being measured, and it is not repeatable on this class. |
| 7 a teacher with students who have visits | `vstand.active@vstand.flowos.ua` (teacher, accepted into the stand) | `/practitioner/students`, `/practitioner/students/{personid}` | three students «Марія», «Дарина», «Софія» (`vstand.crowd1..3`, the space's linked clients) with source «Verification Stand · студія»; two classes already conducted (day -3 with all three, day -1 with two): the card says «Відвідування 2 · останнє сьогодні». **«Останнє» reads «сьогодні» whatever the class date — a visit is stamped when the act is sealed, which is the seed's moment, not the class's.** «Ходять» stays 0 (a student walks after more visits); no plan «3 з 8» (it needs the teacher's own learning plan). |
| 8 three people asking for the same class | `vstand.host@…` | `/admin/demand` | «Запити на заняття · понеділок · 15:00 · групове · 3 людини» (day +5, three open requests from `vstand.crowd1..3` to `vstand.active`) and «Інтерес до дисциплін · Yin · 3 людини». A request expires when its window passes, so a boot after day +5 asks again; the guard is the demand itself. |
| 9 rent for a studio-less teacher | `vstand.renter@vstand.flowos.ua` (a teacher with no studio; the landlord is `vstand`) | `/practitioner/rent-charges`; the landlord side is `vstand.host` on `/me/feed` | a lease of 120 days (300 ₴ a class) and three classes «Йога в оренді · перевірка» (days +10, +12, +14) raising three charges in the states «Оплачено», «Списано», «Очікує». Created once; not topped up after the lease ends. A renter of its own, not `vstand.solo`: the extras scenario tops up `vstand.solo`'s venue-less class only while it has no class in the next 30 days. |
| 10 photos (#9865, D52-P7) | `vstand.host@…` (the space), `vstand.active@…` (the teacher) | `/settings?active=space-profile` (the logo row and its sheet, «Галерея · 4 фото» and its sheet), `/settings` (the avatar shows in the header; the avatar sheet is under «Профіль і вхід») | the space has a logo and four gallery photos (the first is the cover); the teacher has an avatar and four gallery photos. Made once and only while empty, so a photo removed or replaced on the stand stays as left. The empty forms (no logo → the letters «VS», «Галерея · 0 фото») are no longer on `vstand`; press «Прибрати» to get them back. |

`node .claude/skills/verify/scripts/probe-10125-states.js 9222 <base> <email> 'Demo!People#2026' student|host|teacher|renter` opens each screen with that account and checks the state (with a negative control: a marker no seed writes must NOT be found).

All nine states of #10125 and the photos of #9865 are seeded; the probe has four roles (`student|host|teacher|renter`).
