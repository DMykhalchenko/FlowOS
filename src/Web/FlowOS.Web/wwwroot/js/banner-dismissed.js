// SPDX-License-Identifier: Apache-2.0
// The ✕ of the strip «Скоро» and of the card «Повітряна тривога» (DEC-273, DEC-266, #8762): a closed banner stays closed until the next event. Kept per class in the browser
// (localStorage, one JSON list), capped so it cannot grow without end. Storage can be absent or throw (a private window, blocked site data): then nothing is remembered and the
// banner simply shows again — it is a convenience of this viewer, never state.
const KEY = 'flowos-hidden-banners';
const CAP = 60;

function read() {
    try {
        const parsed = JSON.parse(localStorage.getItem(KEY) ?? '[]');
        return Array.isArray(parsed) ? parsed.filter(x => typeof x === 'string') : [];
    } catch {
        return [];
    }
}

export function getHidden() {
    return read();
}

export function hide(key) {
    try {
        const list = read().filter(x => x !== key);
        list.push(key);
        localStorage.setItem(KEY, JSON.stringify(list.slice(-CAP)));
    } catch {
        // Nothing to keep it in: the banner will show again, which is the safe direction.
    }
}
