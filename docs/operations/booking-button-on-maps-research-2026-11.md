# A «Book» button on maps and listings — research, matrix and recommendation

Trace ID: TRC-OPS-MAPS-BOOKING-001 · #7231 (owner request 2026-10-10) · read on 2026-11-18 · research only, nothing connected, no code.

The question: can a person who finds a studio on a map land in FlowOS's booking with one tap, and how. This note only adds what the earlier work (#741, DEC-343, D43-M1, the visibility baseline §7) did not settle. Every row says how it was established: **doc** = read in the platform's own documentation today; **vendor** = third-party guides only; **not verified** = a gap, not a fact.

## 1. What is already decided (not re-opened here)

- A business puts its own booking link in its profile: `/s/{slug}?utm_source=maps&utm_medium=flowos` (DEC-343, D43-S1/M1); the owner's step-by-step is #7637. FlowOS already links *out* to the map (#741, `hasMap`/`sameAs` in JSON-LD).
- «Reserve with Google» (end-to-end reservations, Actions Center): Google's supported-countries table has no row for Ukraine and the policy excludes «membership or subscription services» (read in #9983 §7). Not available.

## 2. Matrix

| Surface | A button that opens our booking page | Automatic placement by FlowOS | Reachable for a Ukrainian studio | Confidence |
|---|---|---|---|---|
| **Google Business Profile** | The «appointment link» field of the profile, set by the business. Whether a profile shows the field depends on its primary category. | **Yes in principle:** the Business Profile Place Actions API has a `locations.placeActionLinks` resource (create / patch / list / delete) with the types `APPOINTMENT` and `ONLINE_APPOINTMENT` and a `ProviderType` `MERCHANT` (a merchant or an agency acting for one) — the model for FlowOS acting for a studio. Access needs a Google Cloud project approved through the «Application for Basic API Access» form (quota 0 until approved, 300 QPM after); the grantor must manage a profile that is **verified and active for 60+ days** with a website; the studio grants FlowOS access (per-tenant OAuth, the Business Profile scope already named in `google-integration-blueprint.md`). | The manual link: yes. The API: no country limit is stated on the resource page; Google's approval for us is **not verified**. | **doc** (resource, enums, prerequisites). Category-dependence of the field: **vendor**. |
| **Apple Maps** (Apple Business Connect, «Apple Business» since 14 Apr 2026) | «Book Now» / «Make an Appointment» action links that open a Universal Link registered for the location. | Apple's partner model (aggregators such as Yext or Uberall do it for brands). No public self-serve API for us was found. | **Not verified.** Apple says Apple Business is available in 200+ countries and regions and that not every feature is in every one; action-link availability for Ukraine and the category limits are not stated in anything read. | **vendor** + Apple newsroom (the rename and migration only). |
| **Meta (Facebook Page, Instagram)** | A «Book Now» call-to-action button on a Facebook Page; on Instagram an action button (Contact options), in practice offered through a booking partner's integration. | Only through Meta's partner path or the Page's own CTA field; touches the Messenger / App Review work already open (#5374, `meta-app-review-pack.md`). | Pages and CTAs work in Ukraine; whether an Instagram booking action needs an approved partner is **not verified** — vendors disagree. | **vendor** only (Meta's own help page could not be opened). |
| **Waze** | No business booking link found. | — | — | **not verified** (nothing found is not proof of absence). |
| **Visicom** (named in D43-M1) | A listing link, by hand. | None found. | A Ukrainian map; presence and the card's link field not checked. | **not verified**. |
| **2GIS** | A listing link. | Not researched beyond coverage. | **Conflicting:** one aggregator lists Ukrainian cities, another source says the company maps only Russia, the CIS, the UAE and Cyprus. 2GIS is a Russian company; whether to be in it at all is a product and reputation call for the owner, not a technical one. | **conflicting**; the recommendation below leaves it out. |
| **Markup on our pages** (`ReserveAction` / `potentialAction` in JSON-LD, `Event` / `Offer`) | — | A third party picks it up by itself, with no OAuth. | **Not verified:** nothing read says Google turns `ReserveAction` into a button for a business outside its reservation programmes. There is none in the code today. | **not verified** — an hour of reading Google's structured-data docs and a Rich Results test settles it. |

## 3. Integration models, and which is real per surface

- **(a) The studio pastes our link into its profile** — real everywhere; it is today's path (#7637). Attribution already works through `utm_source=maps` (D43-S1).
- **(b) FlowOS writes the link through an API on the studio's behalf** — real **only for Google** (Place Actions API, `MERCHANT` provider), behind Google's access approval and the studio's grant. Apple and Meta have no self-serve equivalent found.
- **(c) Markup that a platform picks up by itself** — unproven for every surface above.

## 4. Where the button should lead

The studio page `/s/{slug}` for a business with a few classes. A specific class `/s/{slug}/book/{SlotId}` is wrong for a map button (the class is gone by the time the link is read). The `<booking-door>` widget (#7229) is for the studio's own site, not for a map card. One link per location, with the location already chosen (a vendor note on Google: the appointment link should preselect the location). UTM: `utm_source=maps` (Google), `apple-maps`, `facebook` / `instagram`, always `utm_medium=flowos` — the same rule as DEC-343, so the source shows next to the booking in «Оплати» and «Учні».

## 5. Recommendation

1. **Keep (a) as the product path now** and make it better, not bigger: the owner's instruction per surface (Google, Apple, Facebook / Instagram, Visicom) with the exact link per studio generated in settings (the `?utm_source=…` variants above), so a studio copies one string per platform.
2. **Google (b) is the only automation worth a spike, and it is a spike, not a build:** submit the Basic API Access application (needs the owner's Cloud project and a verified profile older than 60 days), then check on one real profile that `APPOINTMENT` / `ONLINE_APPOINTMENT` links show a button for the studio's primary category. Until Google approves, no code. **Open question for the owner:** is FlowOS willing to be the `MERCHANT` agent that holds a studio's Business Profile grant — a new scope on a studio's most valuable listing?
3. **Do not build** «Reserve with Google» (not offered in Ukraine, memberships excluded), and nothing for 2GIS (the owner's call; the data conflicts and the company is Russian).
4. **Three checks that cost little and settle the unverified rows:** (i) read Google's structured-data docs for `ReserveAction`; (ii) open one live Facebook Page and one Instagram professional account and see which booking buttons they offer without a partner; (iii) open Apple Business for a Ukrainian address and see whether «Book Now» exists for the category.

## 5a. Constraints that shape any of the above

- **Several locations.** A studio with more than one venue needs one link per location on every platform (the Place Actions resource is per location; a vendor note says the link should preselect the location). The link generator therefore works per venue, and the studio page already lists its venues — nothing new in the model.
- **A practitioner with no studio** (a venue-less class, DEC-109) has no physical address to put on a map. Such a person has no Business Profile worth the name unless they run it as a service-area business; the button for them is the **link-in-bio** on Instagram / Facebook / their own profile, leading to `/p/{slug}` (their page), not to `/s/{slug}`. This is the cheapest entry point and needs no platform approval — add it to the instructions as its own line («соцмережі, вручну»).
- **Address privacy.** FlowOS must never write an address, a hall or a person's home to a profile. Model (b) touches **only the booking link** (`uri`, type, `isPreferred`) of a profile the studio already owns and verified; the generated text for the studio says exactly that, and nothing is sent without the studio's grant.
- **Pro gating.** The link generator is a string and stays free. A FlowOS write into a Business Profile (model b) is an integration that holds a studio's grant, and whether it is a Pro capability like the other Google integrations is the owner's call — recorded as an open question, not decided here.
- **Cost and contract.** No fee is stated on the Google resource page or in the API prerequisites read; the API access request is a form, and the API terms the studio and FlowOS would accept were **not read**. Apple and Meta: no fee found for a Universal Link action or a Page CTA; partner contracts (an Apple aggregator, a Meta booking partner) were not researched. «Reserve with Google» is a separate programme with its own policy and is out for the reasons in §1.

## 6. What this research did not do

It read no live Business Profile, Apple or Meta account, so the category-dependence of each button is the weakest claim here. The Google API prerequisites and the resource's enums were read on Google's own pages today; the Apple and Meta rows come from vendor guides and Apple's newsroom. Nothing was connected or changed.

Sources: Google — [`locations.placeActionLinks`](https://developers.google.com/my-business/reference/placeactions/rest/v1/locations.placeActionLinks), [Business Profile API prerequisites](https://developers.google.com/my-business/content/prereqs); Apple — [Introducing Apple Business](https://apple.com/newsroom/2026/03/introducing-apple-business-a-new-all-in-one-platform-for-businesses-of-all-sizes), [action links, vendor guide (Uberall)](https://uberall.helpjuice.com/apple-maps-action-links); Meta — vendor guides ([SimplyBook.me](https://news.simplybook.me/social-media-book-now-button/), [Square](https://squareup.com/help/article/7389)); Google Actions Center policy via #9983 §7.

## 7. Follow-ups (cut as issues, children of #4334)

1. **Per-venue booking-link generator with the platform UTM** in the studio's settings, and the owner's step-by-step per surface including the link-in-bio line (model a). Extends #7637.
2. **Google Place Actions spike:** the Basic API Access application and one live-profile check (model b, §5.2) — blocked on the owner's Cloud project and a profile older than 60 days.
3. **Close the unverified rows:** the three checks of §5.4 (ReserveAction docs, a live Page and Instagram account, Apple Business for a Ukrainian address).
