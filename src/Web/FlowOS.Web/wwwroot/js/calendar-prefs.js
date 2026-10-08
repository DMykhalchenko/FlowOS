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
