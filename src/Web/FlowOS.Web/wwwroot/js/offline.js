// SPDX-License-Identifier: Apache-2.0
// offline.html — the page the service worker serves when a navigation finds no network (#7543, DEC-299). It is a static file with no request pipeline and the app's CSP is
// `script-src 'self'`, so its behaviour lives here, not in an inline script (an inline one is refused by the browser and never runs).
(function () {
    // No IStringLocalizer here — mirrors the CookieRequestCultureProvider FlowOS.Web already sets (LocalizationExtensions.cs), Ukrainian-default per #2909.
    if (/(?:^|;\s*)\.AspNetCore\.Culture=[^;]*c%3Den/.test(document.cookie)) {
        document.documentElement.lang = 'en';
        document.querySelector('[data-i18n=title]').textContent = 'No internet';
        document.querySelector('[data-i18n=message]').textContent =
            'This page opens by itself as soon as the connection is back. Your bookings and payments are not lost.';
        document.querySelector('[data-i18n=retry]').textContent = 'Retry';
    }

    // It opens by itself: the browser says when the network is back, and the page the visitor was on is asked for again. No timer, nothing stored.
    window.addEventListener('online', function () { location.reload(); });

    var retry = document.querySelector('[data-i18n=retry]');
    if (retry) retry.addEventListener('click', function () { location.reload(); });
})();
