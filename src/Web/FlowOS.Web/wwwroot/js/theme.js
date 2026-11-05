// SPDX-License-Identifier: Apache-2.0
// --paper token (design-tokens.md): light #e8ddc8, dark #181712. Mirrors the same pair App.razor
// resolves server-side for the initial <meta name="theme-color">, so an in-session toggle (no reload)
// keeps the installed PWA's chrome/status-bar tint from disagreeing with the rendered page.
var FLOWOS_THEME_COLOR = { light: '#e8ddc8', dark: '#181712' };
function flowosSyncThemeColorMeta(theme) {
    var meta = document.querySelector('meta[name=theme-color]');
    if (meta) meta.setAttribute('content', FLOWOS_THEME_COLOR[theme] || FLOWOS_THEME_COLOR.light);
    // The tab icon follows the theme too (board LogoDark): swap the PNG favicons, keep the cache-busting query.
    document.querySelectorAll('link[data-flowos-favicon]').forEach(function (link) {
        var size = link.getAttribute('data-flowos-favicon');
        var query = (link.getAttribute('href') || '').split('?')[1];
        var file = (theme === 'dark' ? 'favicon-dark-' : 'favicon-') + size + '.png';
        link.setAttribute('href', query ? file + '?' + query : file);
    });
}

// Mirrors the RESOLVED theme into a cookie (ThemeCookie.cs) so the SERVER can render the correct
// data-theme on the very next full-page load instead of painting a default and correcting it
// client-side after DOMContentLoaded — the flash fixed in #2398. 1 year, Lax (same-site navigation
// only, no CSRF surface — this isn't an auth/session cookie).
function flowosPersistThemeCookie(theme) {
    document.cookie = 'flowos-theme=' + theme + '; Path=/; Max-Age=31536000; SameSite=Lax';
}

(function () {
    var stored = localStorage.getItem('flowos-theme');
    var theme = stored || (window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');
    document.documentElement.setAttribute('data-theme', theme);
    flowosSyncThemeColorMeta(theme);
    // The IMPLICIT resolution is echoed too, not only an explicit toggle (#4129). Until it was, the
    // server's own no-choice default (flat Light) and this one (the OS preference) were two different
    // answers to the same question, and the disagreement surfaced as the theme flipping at login.
    // Rewritten on EVERY load, so a visitor who changes their OS preference is one navigation stale
    // rather than pinned to whatever it was on their first visit — the cookie tracks the resolution,
    // it does not outrank it. An explicit choice still wins here, via `stored`.
    flowosPersistThemeCookie(theme);
})();

window.flowosTheme = {
    get: function () {
        return document.documentElement.getAttribute('data-theme') || 'light';
    },
    set: function (theme) {
        document.documentElement.setAttribute('data-theme', theme);
        flowosSyncThemeColorMeta(theme);
        localStorage.setItem('flowos-theme', theme);
        flowosPersistThemeCookie(theme);
    },
    // «Як у системі»: nothing stored, so the next load resolves the OS preference (the IIFE above). `getMode` answers what the person CHOSE
    // ('system' when nothing is stored); `get` answers what is painted. `setMode('system')` forgets the choice and paints the OS preference now.
    getMode: function () {
        return localStorage.getItem('flowos-theme') || 'system';
    },
    setMode: function (mode) {
        if (mode !== 'system') {
            window.flowosTheme.set(mode);
            return;
        }
        localStorage.removeItem('flowos-theme');
        var resolved = window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
        document.documentElement.setAttribute('data-theme', resolved);
        flowosSyncThemeColorMeta(resolved);
        flowosPersistThemeCookie(resolved);
    }
};
