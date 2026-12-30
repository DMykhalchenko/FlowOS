// SPDX-License-Identifier: Apache-2.0
// #3839 — registers the app-shell service worker (service-worker.js) and, on the post-logout
// redirect, tells it to purge every cache it owns (defense-in-depth — see that file for why the
// cache never holds tenant data in the first place).
(function () {
    if (!('serviceWorker' in navigator)) return;

    // Own <script src="js/sw-register.js?v=..."> query string carries AssetVersion.Current (the whole build, unlike every other link), so a
    // shell-asset change forces the worker to re-check (registering with a different URL is treated
    // as a fresh update check) without templating this file.
    var version = new URL(document.currentScript.src).searchParams.get('v') || '0';

    window.addEventListener('load', function () {
        navigator.serviceWorker.register('/service-worker.js?v=' + encodeURIComponent(version));
    });

    // AccountEndpoints.HandleLogout redirects to /account/sign-in?signedOut=1.
    var params = new URLSearchParams(location.search);
    if (params.get('signedOut') === '1') {
        navigator.serviceWorker.ready
            .then(function (registration) {
                if (registration.active) registration.active.postMessage({ type: 'CLEAR_CACHES' });
            })
            .catch(function () {});
    }
})();
