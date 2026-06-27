# Accessibility and Responsive Baseline

Trace IDs: TRC-UI-BLUEPRINT-001
Related: #320

## Purpose

Define minimum accessibility and responsive behavior requirements for FlowOS Web UI implementation.

## Accessibility Baseline

All Web UI surfaces must meet WCAG 2.1 AA as the minimum.

Rules:
- Keyboard navigation must reach every interactive control.
- Focus states must be visible and follow workflow order.
- Form controls require labels or accessible names.
- Status must not be communicated by color alone.
- Normal text contrast is at least 4.5:1.
- Large text contrast is at least 3:1.
- Interactive element contrast is at least 3:1 against adjacent background.
- Reduced-motion preference must be respected.
- Error and validation messages must be programmatically associated with fields where applicable.
- Images require alt text unless decorative.

## Responsive Breakpoints

Exact implementation values may evolve, but specs must cover:
- mobile
- tablet
- desktop
- wide desktop where dense admin layouts need constraints

## Mobile Behavior

- Client area prioritizes high-frequency tasks: Home, Book, Membership, Notifications, Profile.
- Tenant admin uses drawer navigation.
- Touch targets should be at least 44 x 44 px where layout permits.
- Tables should become stacked cards, horizontal scroll regions, or simplified list rows depending on data density.
- Critical actions must remain visible without hover.
- Text must not overlap or truncate essential meaning.

## Tablet Behavior

- Preserve list/detail workflows for CRM, schedule, bookings, and attendance.
- Use adaptive sidebar or drawer depending on available width.
- Keep primary action visible without excessive header/sidebar height.

## Desktop Behavior

- Tenant and platform admin use persistent sidebars.
- Data-heavy pages use dense but readable tables.
- Breadcrumbs are required for nested resource details.
- Keyboard shortcuts may be added later but are not required for MVP.

## Visual Stability

- Fixed-format UI elements need stable dimensions.
- Loading, hover, labels, and dynamic content must not shift layout unexpectedly.
- Buttons must fit translated labels or provide responsive wrapping.
- Avoid nested cards and decorative section cards in admin workflows.

## Testing Expectations

Future UI implementation tasks should include:
- keyboard navigation checks
- focus-visible checks
- contrast checks for light and dark themes
- mobile/tablet/desktop responsive screenshots
- reduced-motion verification for animated surfaces
- route guard checks for unauthorized and forbidden states
