// SPDX-License-Identifier: Apache-2.0
// #6140 — «Показати минуле» (ShowPast) persistence, the same mechanism theme.js uses for
// flowos-theme: a 1-year cookie (so the preference survives visits/cell switches, per
// FlowFeedToolbar/spec.md and docs/ui/pages/me/feed/spec.md) mirrored into localStorage for a
// same-tab read with no network round trip. Read once per circuit (FeedPage.OnAfterRenderAsync,
// firstRender) rather than server-side like ThemeCookie: unlike the theme, ShowPast has no
// pre-paint flash to avoid — it only gates which rows a already-rendering feed keeps.

const COOKIE = 'flowos-show-past';

function readCookie() {
    const match = document.cookie.match(new RegExp('(?:^|; )' + COOKIE + '=([^;]*)'));
    return match ? decodeURIComponent(match[1]) : null;
}

export function getShowPast() {
    const stored = localStorage.getItem(COOKIE) ?? readCookie();
    return stored === null ? true : stored === 'true';
}

export function setShowPast(value) {
    const text = value ? 'true' : 'false';
    localStorage.setItem(COOKIE, text);
    document.cookie = COOKIE + '=' + text + '; Path=/; Max-Age=31536000; SameSite=Lax';
}
