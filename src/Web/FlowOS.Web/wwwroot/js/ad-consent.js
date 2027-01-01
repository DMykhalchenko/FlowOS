// SPDX-License-Identifier: Apache-2.0
// DEC-456 (#13976): what the visitor's browser keeps for the Meta notice. An answer lasts for the tab's session; the visitor key is a
// random first-party cookie that exists only after «Дозволити», for the seven days the permission lives. Nothing here holds the click id.

const COOKIE = 'flowos_ad_visitor';
const SEVEN_DAYS = 7 * 24 * 60 * 60;

const answerKey = recipient => `flowos.ad-consent.${recipient}`;

// An old in-app browser has getRandomValues and no randomUUID, and a visitor of an ad often comes in one.
const newKey = () => typeof crypto.randomUUID === 'function'
    ? crypto.randomUUID()
    : '10000000-1000-4000-8000-100000000000'.replace(/[018]/g, c => (c ^ (crypto.getRandomValues(new Uint8Array(1))[0] & (15 >> (c / 4)))).toString(16));

export function answered(recipient) {
    try {
        return sessionStorage.getItem(answerKey(recipient)) !== null;
    } catch {
        return false;
    }
}

export function remember(recipient) {
    try {
        sessionStorage.setItem(answerKey(recipient), '1');
    } catch {
        // A browser without storage asks again on the next page of an ad, and nothing is sent meanwhile.
    }
}

// The key the browser already has, or nothing: a refusal never makes one.
export function known() {
    const found = document.cookie.split('; ').find(c => c.startsWith(`${COOKIE}=`));
    return found ? found.slice(COOKIE.length + 1) : null;
}

// The last permission was taken back: the browser keeps no number of it either.
export function forget() {
    document.cookie = `${COOKIE}=; Max-Age=0; Path=/; SameSite=Lax`;
}

// Below 1024 px the booking is a sheet over the whole page, its scrim included, and the question stands in it (boards SpaceBookAdConsent, EventBookAdConsent).
export function narrow() {
    return matchMedia('(max-width: 1023.98px)').matches;
}

export function visitor() {
    const key = known() ?? newKey();
    const secure = location.protocol === 'https:' ? '; Secure' : '';
    document.cookie = `${COOKIE}=${key}; Max-Age=${SEVEN_DAYS}; Path=/; SameSite=Lax${secure}`;
    return { key, userAgent: navigator.userAgent };
}
