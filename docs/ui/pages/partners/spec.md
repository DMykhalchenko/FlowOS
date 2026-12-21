# `/partners` — «Партнерам»

Boards: `docs/ui/redesign/canvas/PartnersPhone.html` (390), `Partners.html` (1440). The board is the only visual source.

- Public, `LandingLayout`, Ukrainian only (no `/en/` version). Linked from the public footer: the «Спільнота» group on a phone, the quiet line from 1024 px.
- The text is the owner's, in `src/Web/FlowOS.Web.UI/Partners/PartnersCopy.cs`. It states the terms of a paid role: a word changes only with the owner.
- Rules of the copy: no promise of income, the calculation stays labelled as an example, pilot-only facts stay marked as the pilot's.
- The example uses the Pro month prices of `SubscriptionPlanPricing` (500 and 1 500); a price change needs a new example from the owner (`PartnersPageTests`).
- The page has no state, form or signed-in variant.
- While `Release.DeveloperPlatform.Console` is on, «Що далі» ends with a link «Кабінет розробника» to `/developer` (#13019, the entry point proposed in the boards PR #13023).
