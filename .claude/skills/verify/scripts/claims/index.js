// SPDX-License-Identifier: Apache-2.0
// claims/index.js — every claim, in the ORDER claims.js has always run them (the order is part of the
// output: claims share one login per account). Areas live in their own file; this list is the only
// place the order is stated, and it is CHECKED: a claim in an area file that is not listed, a listed id
// with no claim, or an id twice, throws before the runner starts — a split must not be able to lose a
// claim silently.
const access = require('./access');
const sweeps = require('./sweeps');
const public_pages = require('./public-pages');
const theme = require('./theme');
const consent = require('./consent');
const booking = require('./booking');
const profile = require('./profile');
const feed = require('./feed');

const ORDER = [
  'studio-mark-slot-is-filled',
  'reflection-door-exists',
  'teacher-cannot-book-their-own-class',
  'host-cannot-see-privacy-requests',
  'no-crash-banner-admin-settings',
  'no-crash-banner-sweep',
  'no-surface-scrolls-horizontally',
  'public-pages-have-identity-and-a-way-home',
  'locale-switcher-reachable-on-every-public-page',
  'validation-message-ink-clears-aa',
  'discipline-dot-color-changes-with-theme',
  'consent-line-reaches-a-readable-policy',
  'cookie-banner-reaches-a-readable-policy',
  'consent-banner-does-not-capture-the-save-dock',
  'consent-banner-does-not-capture-the-auth-dock',
  'consent-banner-does-not-capture-the-auth-language-switcher',
  'consent-version-bump-actually-re-asks',
  'plate-background-changes-with-theme',
  'booking-step-is-reachable-not-buried',
  'booking-actually-books',
  'profile-nebula-is-full-bleed-and-edge-free',
  'public-profile-avatar-is-cropped-to-the-ring-not-its-intrinsic-size',
  'gallery-drum-opens-on-focus',
  'feed-row-opens-event-detail',
  'feed-create-triggers-are-assist-rows',
  'feed-record-payment-row-opens-its-sheet',
  'cover-file-input-is-visually-hidden',
  'feed-top-plates-dissolve-by-tone',
  'trial-badge-shows-for-an-eligible-newcomer',
  'trial-badge-hidden-for-a-returning-student',
  'scrollbar-canon-is-one-global-rule',
  'gallery-scrolls-on-vertical-wheel',
  'muted-ink-clears-aa-when-composited',
];

const byId = new Map();
for (const c of [...access, ...sweeps, ...public_pages, ...theme, ...consent, ...booking, ...profile, ...feed]) {
  if (byId.has(c.id)) throw new Error(`claims: id "${c.id}" is defined twice`);
  byId.set(c.id, c);
}
const unlisted = [...byId.keys()].filter(id => !ORDER.includes(id));
const missing = ORDER.filter(id => !byId.has(id));
if (unlisted.length || missing.length || new Set(ORDER).size !== ORDER.length)
  throw new Error(`claims: ORDER and the area files disagree — unlisted: [${unlisted}] missing: [${missing}]`);

module.exports = ORDER.map(id => byId.get(id));
