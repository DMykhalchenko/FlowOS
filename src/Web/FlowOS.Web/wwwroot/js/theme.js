(function () {
    var stored = localStorage.getItem('flowos-theme');
    var theme = stored || (window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');
    document.documentElement.setAttribute('data-theme', theme);
})();

window.flowosTheme = {
    get: function () {
        return document.documentElement.getAttribute('data-theme') || 'light';
    },
    set: function (theme) {
        document.documentElement.setAttribute('data-theme', theme);
        localStorage.setItem('flowos-theme', theme);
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
