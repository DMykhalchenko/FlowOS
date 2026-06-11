# Icon System

Source: icon-system-spec.md (TRC-ICON-SYSTEM-001)
Status: Style + density model SETTLED. Full glyph set is a draw/build task.

---

## Style decision

Icons are **thin mono-line**: even contour, single stroke weight, rounded caps, no fills, no variable weight. Fine detail expressed through additional contours (Moto / Material style), not stroke weight.

**Three optical tiers** — each tier is drawn separately, not scaled:

| Tier | Px range | Detail | Where |
|------|----------|--------|-------|
| Small | 16–18px | Minimal — clean silhouette, only essential strokes | favicon-level, inline-with-text, dense mobile nav |
| Medium | 20–24px | Moderate — key identifying details added | standard nav, list rows, buttons, tab bar |
| Large | 28–48px | Rich — full fine-contour detail | dashboard cards, hero, empty-state, feature spots |

Rule: **do not render a Large drawing at 16px** (clogs). Do not blow up Small to 40px (empty). Pick tier by render size.

## Line and geometry rules

- **Stroke weight:** 1.5px at 24px optical box (Medium). At 16px ~1.3px; at 40px ~1.75px. Keep *absolute* weight consistent — `vector-effect: non-scaling-stroke` or tier-specific source.
- **Caps/joins:** round, round. Always.
- **Grid:** 24px base viewBox, 2px padding (20px live area). Snap to whole/half units.
- **Corners:** gentle radius on rectangles (rx ~2 at 24) — washi softness.
- **No fills** by default. Exception: active state in nav may add faint `--take-lo` fill.
- **Colour:** `stroke: currentColor` — inherits text colour. `--sumi-2` default, `--take` active.
- One optional accent detail (a single dot or tick) may use `--take` sparingly where it adds meaning.

## Usage rules

- Icon + label for any functional action. Never icon-alone for actions.
- Decorative icons may stand alone in hero / empty states.
- Status: colour **and** icon/text, never colour alone.
- Streak flame: `--ouchre`, not orange-red.

## Required set by module

```
Core/shell:   dashboard, schedule, bookings, clients, settings, search,
              menu, share, close, chevron, back-arrow, plus
Trust:        tier-seal, trust-dot, milestone-step
Practitioner: profile, discipline-tag, location-pin, instructor
Booking:      calendar, clock, spots, check-confirmed, waitlist
Scheduling:   class, recurring, room, duration
Membership:   membership-card, visits, renew, expiry
Payments:     payment, receipt, refund, exception
Gamification: trophy/star, streak-flame, reward-gift, leaderboard
Shop:         product, order, cart
Content Hub:  page-doc, publish, draft, seo, editor controls
Notifications: bell, success-check, warning-triangle, info
```
