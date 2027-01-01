// SPDX-License-Identifier: Apache-2.0
// DEC-456 (#13976): what the visitor's browser keeps about ads in Meta. The switch of each owner is its own cookie, so a door without this page
// reads it too; the visitor key is a random number that exists only after a form was sent with the switch on. Nothing here holds the click id.

const VISITOR = 'flowos_ad_visitor';
const OFF = 'flowos_ad_off_';
const SEVEN_DAYS = 7 * 24 * 60 * 60;
// The longest a browser keeps a cookie; counted again from each visit that reads it.
const KEPT = 400 * 24 * 60 * 60;

const read = name => document.cookie.split('; ').find(c => c.startsWith(`${name}=`))?.slice(name.length + 1) ?? null;

const write = (name, value, seconds) => {
    const secure = location.protocol === 'https:' ? '; Secure' : '';
    document.cookie = `${name}=${value}; Max-Age=${seconds}; Path=/; SameSite=Lax${secure}`;
};

const offName = owner => OFF + owner.replace(':', '_');

// An old in-app browser has getRandomValues and no randomUUID, and a visitor of an ad often comes in one.
const newKey = () => typeof crypto.randomUUID === 'function'
    ? crypto.randomUUID()
    : '10000000-1000-4000-8000-100000000000'.replace(/[018]/g, c => (c ^ (crypto.getRandomValues(new Uint8Array(1))[0] & (15 >> (c / 4)))).toString(16));

// Marketing refused in the cookie notice. No choice made is not a refusal.
export function refused() {
    try {
        const choice = JSON.parse(decodeURIComponent(read('flowos-consent') ?? 'null'));
        return choice?.decided === true && choice.marketing !== true;
    } catch {
        return false;
    }
}

export function isOff(owner) {
    if (read(offName(owner)) === null) {
        return false;
    }
    write(offName(owner), '1', KEPT);
    return true;
}

// Answers the key the browser already has, so that what it left can be deleted; never makes one.
export function turnOff(owner) {
    write(offName(owner), '1', KEPT);
    return known();
}

export function turnOn(owner) {
    write(offName(owner), '', 0);
}

export function known() {
    return read(VISITOR);
}

export function forget() {
    write(VISITOR, '', 0);
}

// A form was sent: the key and the browser's name for Meta, or nothing when the switch is off or marketing is refused.
export function visitor(owner) {
    if (isOff(owner) || refused()) {
        return null;
    }
    const key = known() ?? newKey();
    write(VISITOR, key, SEVEN_DAYS);
    return { key, userAgent: navigator.userAgent };
}

// The link stands while marketing is not refused, and follows the choice made on this very page.
export function follow(link) {
    const draw = () => {
        if (!link.isConnected) {
            removeEventListener('flowos:consent-changed', draw);
            return;
        }
        link.hidden = refused();
    };
    addEventListener('flowos:consent-changed', draw);
    draw();
}
