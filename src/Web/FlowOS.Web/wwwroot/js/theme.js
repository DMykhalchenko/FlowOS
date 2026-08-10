// --paper token (design-tokens.md): light #e8ddc8, dark #181712. Mirrors the same pair App.razor
// resolves server-side for the initial <meta name="theme-color">, so an in-session toggle (no reload)
// keeps the installed PWA's chrome/status-bar tint from disagreeing with the rendered page.
var FLOWOS_THEME_COLOR = { light: '#e8ddc8', dark: '#181712' };
function flowosSyncThemeColorMeta(theme) {
    var meta = document.querySelector('meta[name=theme-color]');
    if (meta) meta.setAttribute('content', FLOWOS_THEME_COLOR[theme] || FLOWOS_THEME_COLOR.light);
}

(function () {
    var stored = localStorage.getItem('flowos-theme');
    var theme = stored || (window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');
    document.documentElement.setAttribute('data-theme', theme);
    flowosSyncThemeColorMeta(theme);
})();

window.flowosTheme = {
    get: function () {
        return document.documentElement.getAttribute('data-theme') || 'light';
    },
    set: function (theme) {
        document.documentElement.setAttribute('data-theme', theme);
        flowosSyncThemeColorMeta(theme);
        localStorage.setItem('flowos-theme', theme);
        // Mirrors localStorage into a cookie (ThemeCookie.cs) so the SERVER can render the correct
        // data-theme on the very next full-page load instead of painting the anon-default-light and
        // correcting it client-side after DOMContentLoaded — the flash fixed in #2398. 1 year, Lax
        // (same-site navigation only, no CSRF surface — this isn't an auth/session cookie).
        document.cookie = 'flowos-theme=' + theme + '; Path=/; Max-Age=31536000; SameSite=Lax';
        // Public surfaces (landing/auth) carry their own [data-theme] that shadows <html> (the anon
        // default-light). Keep them in sync with an explicit user choice so the toggle works there
        // too and the choice is honored across landing ↔ auth (#2234).
        document.querySelectorAll('[data-public-surface]').forEach(function (el) {
            el.setAttribute('data-theme', theme);
        });
    },
    // On load, honor an EXPLICIT stored choice on public surfaces (which otherwise default to light
    // for anonymous visitors). No stored choice → leave the server-rendered light default untouched.
    syncPublicSurfaces: function () {
        var stored = localStorage.getItem('flowos-theme');
        if (!stored) return;
        document.querySelectorAll('[data-public-surface]').forEach(function (el) {
            el.setAttribute('data-theme', stored);
        });
    }
};

if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', window.flowosTheme.syncPublicSurfaces);
} else {
    window.flowosTheme.syncPublicSurfaces();
}
