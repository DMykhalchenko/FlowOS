// SPDX-License-Identifier: Apache-2.0
// #6962 — which followed sources the student's calendar shows. Same mechanism as feed-prefs.js / theme.js:
// a 1-year cookie mirrored into localStorage, read once per circuit. The stored value is the list of HIDDEN
// sources, so an empty / unreadable store means "all shown" — the default the owner chose.

const KEY = 'flowos-calendar-sources';
const SOURCES = ['FollowedTeacher', 'FollowedStudio'];

function readCookie(name) {
    const match = document.cookie.match(new RegExp('(?:^|; )' + name + '=([^;]*)'));
    return match ? decodeURIComponent(match[1]) : null;
}

export function getHidden() {
    try {
        const parsed = JSON.parse(localStorage.getItem(KEY) ?? readCookie(KEY));
        return Array.isArray(parsed) ? parsed.filter(v => SOURCES.includes(v)) : [];
    } catch {
        return [];
    }
}

export function setHidden(hidden) {
    const json = JSON.stringify(hidden.filter(v => SOURCES.includes(v)));
    try {
        localStorage.setItem(KEY, json);
    } catch { /* storage blocked: the cookie below still carries it */ }
    document.cookie = KEY + '=' + encodeURIComponent(json) + '; Path=/; Max-Age=31536000; SameSite=Lax';
}

// #7228 — text inside the Month day-cell indicator. A device setting like the source filter and the theme:
// '1' = on; absent / unreadable = off, the owner's default. Switched in Налаштування → Вигляд, read by FlowCalendar.
const TEXT_KEY = 'flowos-calendar-text';

export function getText() {
    try {
        return (localStorage.getItem(TEXT_KEY) ?? readCookie(TEXT_KEY)) === '1';
    } catch {
        return false;
    }
}

export function setText(on) {
    const value = on ? '1' : '0';
    try {
        localStorage.setItem(TEXT_KEY, value);
    } catch { /* storage blocked: the cookie below still carries it */ }
    document.cookie = TEXT_KEY + '=' + value + '; Path=/; Max-Age=31536000; SameSite=Lax';
}

// #8201 — the week grid's visible hours (board DeskCalWeekHours): 'auto' or 'from-to'. A device setting like the two above; absent / unreadable = auto, the owner's default.
const HOURS_KEY = 'flowos-calendar-hours';

export function getHours() {
    try {
        const value = localStorage.getItem(HOURS_KEY) ?? readCookie(HOURS_KEY);
        return /^\d{1,2}-\d{1,2}$/.test(value ?? '') ? value : null;
    } catch {
        return null;
    }
}

export function setHours(value) {
    try {
        localStorage.setItem(HOURS_KEY, value);
    } catch { /* storage blocked: the cookie below still carries it */ }
    document.cookie = HOURS_KEY + '=' + encodeURIComponent(value) + '; Path=/; Max-Age=31536000; SameSite=Lax';
}

// #8201 C2f — whether this window is a phone, i.e. below the 768 px where the filter row is drawn (the stylesheet's own breakpoint).
export function isPhoneWidth() {
    try {
        return window.matchMedia('(max-width: 767.98px)').matches;
    } catch {
        return false;
    }
}
