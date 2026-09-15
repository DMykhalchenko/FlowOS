// SPDX-License-Identifier: Apache-2.0
/* Progressive enhancement for the public feedback form (#4153). The form is fully functional
   without JS (server-side validation + PRG redirect); this only adds the live states the spec asks
   for — disable-until-valid and a loading label that also blocks a double-submit. Message AND email
   are required (#5604 — an anonymous visitor has no other way to be reached); name stays optional. */
(function () {
    function init() {
        var form = document.querySelector('[data-feedback-form]');
        if (!form) return;

        var submit = form.querySelector('#fb-submit');
        var email = form.querySelector('#fb-email');
        var message = form.querySelector('#fb-message');
        if (!submit || !email || !message) return;

        var label = submit.querySelector('.fb-key-text');
        var loadingText = submit.getAttribute('data-loading-label');

        function emailLooksValid(value) {
            // A light client-side gate only — the server (Email VO) is the real validator. Required
            // now (#5604), so an empty value no longer passes.
            return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value);
        }

        function refresh() {
            var ok = message.value.trim().length > 0 && emailLooksValid(email.value.trim());
            submit.disabled = !ok;
        }

        [email, message].forEach(function (field) {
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
