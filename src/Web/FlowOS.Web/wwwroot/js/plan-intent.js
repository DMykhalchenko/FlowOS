// SPDX-License-Identifier: Apache-2.0
// #12528 (D52-J) — the sign of a TAP behind a guest's «Почати» on a published plan. The tap opens the sheet of ways to sign in, and the way
// back is a link (`/p/{slug}?plan={plan}&start=1`); a link alone must never put anyone on a plan — an address in a mail or a chat would
// enrol every signed-in visitor who opens it. So the tap leaves a short-lived mark for THIS plan in this browser (localStorage, not
// sessionStorage: signing in by a link from the mail opens another tab), and the page starts the plan only when it finds the mark for it.
// Reading removes it: one tap, one start. The same shape as follow-intent.js and seek-intent.js.
const KEY = 'flowos.plan-intent';
const LIFETIME_MS = 30 * 60 * 1000;

export function mark(plan) {
    try {
        localStorage.setItem(KEY, JSON.stringify({ plan: String(plan).toLowerCase(), exp: Date.now() + LIFETIME_MS }));
    } catch {
        // Storage blocked (a private window): no mark, so nothing is started afterwards — the person presses the key again.
    }
}

export function take(plan) {
    try {
        const raw = localStorage.getItem(KEY);
        localStorage.removeItem(KEY);
        if (!raw) return false;
        const mark = JSON.parse(raw);
        return !!mark && mark.plan === String(plan).toLowerCase() && mark.exp > Date.now();
    } catch {
        return false;
    }
}
