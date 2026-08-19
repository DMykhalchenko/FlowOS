// SPDX-License-Identifier: Apache-2.0
// Progressive enhancement for the public conversion form (#2635). The form is fully functional
// without JS (server-side validation + PRG redirect); this only adds the live states the spec asks
// for — disable-until-valid and a loading label that also blocks a double-submit. IIFE pattern,
// mirroring theme.js / attribution.js. CSP-safe: external file, no inline handlers.
(function () {
    function init() {
        var form = document.querySelector('[data-conversion-form]');
        if (!form) return;

        var submit = form.querySelector('#cf-submit');
        var name = form.querySelector('#cf-name');
        var email = form.querySelector('#cf-email');
        var city = form.querySelector('#cf-city');
        if (!submit || !name || !email || !city) return;

        var label = submit.querySelector('.cf-key-text');
        var loadingText = submit.getAttribute('data-loading-label');

        function emailLooksValid(value) {
            // A light client-side gate only — the server (Email VO) is the real validator.
            return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value);
        }

        function refresh() {
            var ok = name.value.trim().length > 0
                && city.value.trim().length > 0
                && emailLooksValid(email.value.trim());
            submit.disabled = !ok;
        }

        [name, email, city].forEach(function (field) {
            field.addEventListener('input', refresh);
            field.addEventListener('blur', refresh);
        });
        refresh();

        form.addEventListener('submit', function () {
            // Let the browser submit; then lock the button so a slow network can't double-post.
            submit.disabled = true;
            if (label && loadingText) label.textContent = loadingText;
        });
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }
})();
