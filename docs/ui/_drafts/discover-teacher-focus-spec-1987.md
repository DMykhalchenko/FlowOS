# Spec — Discover feed-item = teacher focus + avatar aura (#1987)

Status: **APPROVED (Smith, 2026-07-04) — implemented.** Q1 = primary discipline (MVP); Q2 = (a) «Teacher · Studio» eyebrow. Parent #1414 · Source: staging #1983 (00:23) · Canon: component-canon §6/§7, page-canon §hero.

## Problem
In Discover the feed-item's focus is the **teacher**, but the card surfaces no teacher identity: `DiscoverySlotFeedItemDto` returns `AccentElement => null` and `InstructorPhotoUrl => null`, so `FlowAvatar` renders **no aura and no photo** (the initial only). Canon §7: the avatar is a frosted core over a **discipline-light aura** (hue ← the person's disciplines) — "on cards it is a miniature of the profile aura." The teacher's aura is currently missing.

## Design rationale (frontend-ux Step 1)
- *Who/where*: Student browsing Discover, iPhone-first. The item answers "who teaches this, and is it my kind of practice?" → the teacher is the focus.
- *Primary action*: recognise the teacher (avatar + aura + name) → open the class.
- *Placement (canon)*: person = circle/nebula (§0/§7); focus row = full-size avatar with aura + lit take line (§6). The aura carries the teacher's **accumulated disciplines**, not the class's discipline (§7 line 112).
- *Not adding*: no trust number (§7 — never numeric), no new avatar treatment (reuse `FlowAvatar`), no per-class discipline recolouring of the aura.

## The change (canon-aligned)
1. **Scheduling — surface the instructor's actor id** (no new query; the roster is already loaded):
   `PublicSlotDto` (`GetPublicOpenSlotsQuery.cs`) gains `Guid? InstructorActorId`, mapped from the already-loaded `StudioInstructor.LinkedActorId` in the handler. Scheduling exposes only the actor id — it does **not** reference Practitioner.
2. **Web — resolve the teacher's disciplines + avatar** (mirrors `NewStudentsFeedSource`, the established Web-layer join): `DiscoveryFeedSource` injects `GetOwnPractitionerProfileHandler`; per slot with an actor id it resolves the profile and sets `AccentElement = profile.Disciplines[0].Element` and `InstructorPhotoUrl = profile.AvatarRef`. (Per-actor `FindByActorAsync`, same N+1 the NewStudents feed accepts at MVP scale.)
3. **`DiscoverySlotFeedItemDto`** returns those instead of `null`.
4. **`FlowCard`** forwards the photo to the avatar: `ImageSrc="/media/{InstructorPhotoUrl}"` (currently FlowCard never passes `ImageSrc` — a latent gap; FlowAvatar already supports it). This is a general FlowCard improvement — any feed that populates a photo now shows it.

## Open questions (Smith)
- **Q1 — aura breadth**: light the aura from the teacher's **primary discipline** only (`Disciplines[0]`, mirrors NewStudents, MVP) or the **full multi-discipline nebula** (canon-ideal "accumulated light across disciplines", needs FlowCard/DTO to carry a weighted element map)? *Recommend primary now; multi-discipline aura as a follow-up.*
- **Q2 — teacher name in the card**: today the card body is `StudioName` (eyebrow) + class `Title`; the teacher name only seeds the avatar initial, never shown as text. To make the teacher the focus, surface the name. Options:
  - (a) eyebrow becomes **«Teacher · Studio»** (teacher first), title stays the class;
  - (b) add a dedicated **teacher line** under the title;
  - (c) avatar + aura only, no name text (minimal).
  *Recommend (a) — teacher-first eyebrow, one line, no new row.*

## Test plan
- `DiscoveryFeedSource`: given a slot whose instructor links to a profile with disciplines, the item carries `AccentElement` + `InstructorPhotoUrl`; no actor link → neutral (no aura), no crash.
- `PublicSlotDto`/handler: `InstructorActorId` projected from `LinkedActorId`.
- `FlowCard`: passes `ImageSrc` when the item has a photo; aura renders when `AccentElement` set.
- Visual: Discover card at 390/1440, teacher avatar with aura.
