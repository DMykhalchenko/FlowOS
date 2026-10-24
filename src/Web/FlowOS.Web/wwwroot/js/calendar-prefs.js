// SPDX-License-Identifier: Apache-2.0
// Device settings of the calendar, each a 1-year cookie mirrored into localStorage and read once per circuit (the same mechanism as feed-prefs.js / theme.js).

function readCookie(name) {
    const match = document.cookie.match(new RegExp('(?:^|; )' + name + '=([^;]*)'));
    return match ? decodeURIComponent(match[1]) : null;
}

// #7228 — text inside the Month day-cell indicator. A device setting like the theme:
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

// #8459 — the FlowFilter row's choices (role / format / status / discipline; the search text is not kept): one JSON object, a device setting like the three above.
// Absent / unreadable = nothing chosen, the filter's own defaults.
const FILTER_KEY = 'flowos-calendar-filter';

export function getFilter() {
    try {
        return localStorage.getItem(FILTER_KEY) ?? readCookie(FILTER_KEY);
    } catch {
        return null;
    }
}

export function setFilter(json) {
    try {
        localStorage.setItem(FILTER_KEY, json);
    } catch { /* storage blocked: the cookie below still carries it */ }
    document.cookie = FILTER_KEY + '=' + encodeURIComponent(json) + '; Path=/; Max-Age=31536000; SameSite=Lax';
}
