// SPDX-License-Identifier: Apache-2.0
// #6172 — the feed's period scope («Сьогодні · Тиждень · Усе») persistence, the same mechanism theme.js
// uses for flowos-theme: a 1-year cookie (so the choice survives visits/cell switches) mirrored into
// localStorage for a same-tab read with no network round trip. Read once per circuit
// (FeedPage.OnAfterRenderAsync, firstRender). The read is only possible once the circuit is up, so until it
// settles FeedPage holds the cell in its loading placeholder (#6600): painting rows under the default «Усе»
// and re-filtering a beat later WAS a visible flash (this comment used to say there was none to avoid).
//
// It SUPERSEDES #6140's «Показати минуле» cookie rather than translating it: «hide the past» has no
// equivalent segment — every narrower segment also bounds the future — so an old choice is dropped and
// the feed starts at «Усе», which is what ShowPast=true showed.

const COOKIE = 'flowos-feed-period';
const LEGACY = 'flowos-show-past';
const PERIODS = ['Today', 'Week', 'All'];

function readCookie(name) {
    const match = document.cookie.match(new RegExp('(?:^|; )' + name + '=([^;]*)'));
    return match ? decodeURIComponent(match[1]) : null;
}

export function getPeriod() {
    if (readCookie(LEGACY) !== null || localStorage.getItem(LEGACY) !== null) {
        localStorage.removeItem(LEGACY);
        document.cookie = LEGACY + '=; Path=/; Max-Age=0; SameSite=Lax';
    }
    const stored = localStorage.getItem(COOKIE) ?? readCookie(COOKIE);
    return PERIODS.includes(stored) ? stored : 'All';
}

export function setPeriod(value) {
    if (!PERIODS.includes(value)) return;
    localStorage.setItem(COOKIE, value);
    document.cookie = COOKIE + '=' + value + '; Path=/; Max-Age=31536000; SameSite=Lax';
}
