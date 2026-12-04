// SPDX-License-Identifier: Apache-2.0
// #12147 (D52-X63g) — the sign of a TAP behind a guest's «Надіслати запит» on a «Шукаю» form. The tap opens the sheet of ways to sign
// in, and the way back is a link (`…/шукаю?…&send=1`); a link alone must never send a request — an address in a mail or a chat would
// make every signed-in visitor ask for a class they never chose. So the tap leaves a short-lived mark for THIS form in this browser
// (localStorage, not sessionStorage: signing in by a link from the mail opens another tab), and the page sends only when it finds the
// mark for its own form. Reading removes it: one tap, one request. The same shape as follow-intent.js.
const KEY = 'flowos.seek-intent';
const LIFETIME_MS = 30 * 60 * 1000;

export function mark(form) {
    try {
        localStorage.setItem(KEY, JSON.stringify({ form: String(form).toLowerCase(), exp: Date.now() + LIFETIME_MS }));
    } catch {
        // Storage blocked (a private window): no mark, so nothing is sent afterwards — the person presses the key again.
    }
}

export function take(form) {
    try {
        const raw = localStorage.getItem(KEY);
        localStorage.removeItem(KEY);
        if (!raw) return false;
        const mark = JSON.parse(raw);
        return !!mark && mark.form === String(form).toLowerCase() && mark.exp > Date.now();
    } catch {
        return false;
    }
}
