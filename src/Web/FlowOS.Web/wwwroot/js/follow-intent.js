// SPDX-License-Identifier: Apache-2.0
// #7319 3a-2 — the sign of a TAP behind «В обране». A guest's tap on the button opens the sheet of ways to sign in, and
// the way back is a link (`/p/{slug}?follow=1`); a link alone must never follow anyone — an address in a mail or a chat
// would make every signed-in visitor a follower of whoever it names. So the tap leaves a short-lived mark in THIS browser
// (localStorage, not sessionStorage: signing in by a link from the mail opens another tab), and the page finishes the follow
// only when it finds the mark for its own slug. Reading removes it: one tap, one follow.
const KEY = 'flowos.follow-intent';
const LIFETIME_MS = 30 * 60 * 1000;

export function mark(slug) {
    try {
        localStorage.setItem(KEY, JSON.stringify({ slug: String(slug).toLowerCase(), exp: Date.now() + LIFETIME_MS }));
    } catch (e) {
        // Storage blocked (a private window): no mark, so nothing is finished afterwards — the person taps again.
    }
}

export function take(slug) {
    try {
        const raw = localStorage.getItem(KEY);
        localStorage.removeItem(KEY);
        if (!raw) return false;
        const mark = JSON.parse(raw);
        return !!mark && mark.slug === String(slug).toLowerCase() && mark.exp > Date.now();
    } catch (e) {
        return false;
    }
}
