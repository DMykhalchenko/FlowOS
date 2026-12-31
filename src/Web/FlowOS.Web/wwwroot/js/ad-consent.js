// SPDX-License-Identifier: Apache-2.0
// DEC-456 (#13976): what the visitor's browser keeps for the Meta notice. An answer lasts for the tab's session; the visitor key is a
// random first-party cookie that exists only after «Дозволити», for the seven days the permission lives. Nothing here holds the click id.

const COOKIE = 'flowos_ad_visitor';
const SEVEN_DAYS = 7 * 24 * 60 * 60;

const answerKey = recipient => `flowos.ad-consent.${recipient}`;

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

export function visitor() {
    const found = document.cookie.split('; ').find(c => c.startsWith(`${COOKIE}=`));
    const key = found ? found.slice(COOKIE.length + 1) : crypto.randomUUID();
    const secure = location.protocol === 'https:' ? '; Secure' : '';
    document.cookie = `${COOKIE}=${key}; Max-Age=${SEVEN_DAYS}; Path=/; SameSite=Lax${secure}`;
    return { key, userAgent: navigator.userAgent };
}
