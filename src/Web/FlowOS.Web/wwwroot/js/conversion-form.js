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
        // The board's request form (#7575) asks for the space, the city and one contact; the earlier one for a name,
        // an e-mail and the city. Either way the key waits for what the form requires.
        var request = form.hasAttribute('data-request-form');
        var email = form.querySelector('#cf-email');
        var fields = (request ? ['#cf-space', '#cf-city', '#cf-contact'] : ['#cf-name', '#cf-email', '#cf-city'])
            .map(function (selector) { return form.querySelector(selector); });
        if (!submit || fields.some(function (field) { return !field; })) return;

        var label = submit.querySelector('.cf-key-text');
        var loadingText = submit.getAttribute('data-loading-label');

        function emailLooksValid(value) {
            // A light client-side gate only — the server (Email VO) is the real validator.
            return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value);
        }

        function refresh() {
            var ok = fields.every(function (field) {
                var value = field.value.trim();
                return field === email ? emailLooksValid(value) : value.length > 0;
            });
            submit.disabled = !ok;
        }

        fields.forEach(function (field) {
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
