// Password reveal toggle. Delegated on document so it survives Blazor
// InteractiveServer re-renders and works under CSP `script-src 'self'`
// (inline on* handlers are blocked, so the markup cannot call this directly).
document.addEventListener('click', function (e) {
    var btn = e.target.closest('.field-toggle-btn');
    if (btn === null)
        return;

    var id = btn.getAttribute('aria-controls');
    var input = id ? document.getElementById(id) : btn.previousElementSibling;
    if (input === null)
        return;

    var reveal = input.type === 'password';
    input.type = reveal ? 'text' : 'password';
    btn.setAttribute('aria-label', reveal ? 'Hide password' : 'Show password');
    btn.classList.toggle('pwd-revealed', reveal);
});

// Theme toggle on the static-SSR public surface (auth pages). Delegated for the same reason as the
// password toggle above; flips the stored theme via flowosTheme, which re-themes the public surface
// (#2234). The moon/sun glyph is swapped purely by CSS off the nearest [data-theme].
document.addEventListener('click', function (e) {
    var btn = e.target.closest('[data-theme-toggle]');
    if (btn === null || !window.flowosTheme)
        return;

    window.flowosTheme.set(window.flowosTheme.get() === 'dark' ? 'light' : 'dark');
});

// #2861 — the browser's IANA timezone (e.g. "Europe/Kyiv"), for quiet-hours capture. Falls back to "UTC"
// if the runtime cannot resolve one. Called from NotificationsSettingsBody via IJSRuntime.
window.flowosResolvedTimeZone = function () {
    try {
        return Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC';
    } catch (e) {
        return 'UTC';
    }
};
