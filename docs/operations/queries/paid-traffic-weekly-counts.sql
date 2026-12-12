-- #12748 — weekly counts for a studio's paid-traffic test. Read-only, counts only: no booking, person or slot in the answer.
--
--   psql -v slug=syntez -v since=2026-12-14 -f paid-traffic-weekly-counts.sql
--
-- Rows: week (Monday, Europe/Kyiv) x measure x touch ('first' | 'last') x utm_medium x utm_campaign. '-' = that touch has no such tag
-- (a direct visitor, or a referrer only).
--   public_booking    booked on the public page or the widget, a move's replacement left out (as the channel counts leave it out)
--   first_visit       those of public_booking claimed as a first (trial) visit
--   purchase          membership purchases requested (paid or not), gifts included
--   purchase_completed  those of purchase that were completed
-- Not counted: staff, Telegram and in-app bookings, and a teacher's own class in the studio's hall (no booked_through).
-- Cancelled bookings are counted: the question is what the traffic brought.
BEGIN TRANSACTION READ ONLY;

WITH studio AS (
    SELECT id FROM platform.tenants WHERE slug = :'slug'
),
events AS (
    SELECT m.measure, b.requested_at_utc AS at, b.attribution, b.last_touch
    FROM booking.bookings b
    JOIN studio s ON s.id = b.tenant_id
    CROSS JOIN LATERAL (VALUES ('public_booking', true), ('first_visit', b.is_trial)) AS m(measure, applies)
    WHERE m.applies
      AND b.booked_through IN ('PublicPage', 'Widget')
      AND b.rescheduled_from_booking_id IS NULL
    UNION ALL
    SELECT m.measure, p.requested_at, p.attribution, p.last_touch
    FROM memberships.membership_purchases p
    JOIN studio s ON s.id = p.tenant_id
    CROSS JOIN LATERAL (VALUES ('purchase', true), ('purchase_completed', p.status = 2)) AS m(measure, applies)
    WHERE m.applies
)
SELECT
    date_trunc('week', e.at AT TIME ZONE 'Europe/Kyiv')::date AS week,
    e.measure,
    t.touch,
    COALESCE(t.value ->> 'UtmMedium', '-') AS utm_medium,
    COALESCE(t.value ->> 'UtmCampaign', '-') AS utm_campaign,
    count(*) AS total
FROM events e
CROSS JOIN LATERAL (VALUES ('first', e.attribution), ('last', e.last_touch)) AS t(touch, value)
WHERE e.at >= (:'since'::date)::timestamp AT TIME ZONE 'Europe/Kyiv'
GROUP BY 1, 2, 3, 4, 5
ORDER BY 1, 2, 3, 4, 5;

COMMIT;
