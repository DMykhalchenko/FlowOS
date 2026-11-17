// SPDX-License-Identifier: Apache-2.0
// DEC-294 item 3 / D33-D3 — the rules of a new password tick as it is typed. Delegated on document like auth-code-autosubmit.js: the static-SSR auth forms have no
// circuit and no IJSRuntime. A list is `[data-pw-rules="<field name>"]`; each row names what it needs in `data-pw-rule` (`len:10`, `upper`, `lower`, `digit`,
// `symbol`), and the server writes both from the same IdentityOptions the reset is judged by, so this file knows no number of its own.
//
// The tests are Identity's own, character by character: upper and lower are the Unicode letter cases, a digit is 0-9 (Identity checks `c >= '0' && c <= '9'`), a
// symbol is any character that is neither letter nor digit, the length counts UTF-16 units as .NET does.
(function () {
    'use strict';

    var TESTS = {
        upper: function (v) { return /\p{Lu}/u.test(v); },
        lower: function (v) { return /\p{Ll}/u.test(v); },
        digit: function (v) { return /[0-9]/.test(v); },
        symbol: function (v) { return /[^\p{L}\p{N}]/u.test(v); }
    };

    function met(tokens, value) {
        return tokens.split(' ').every(function (t) {
            if (t.indexOf('len:') === 0) return value.length >= parseInt(t.slice(4), 10);
            return TESTS[t] ? TESTS[t](value) : false;
        });
    }

    document.addEventListener('input', function (e) {
        var field = e.target;
        if (!(field instanceof HTMLInputElement) || !field.form || !field.name) return;

        var lists = field.form.querySelectorAll('[data-pw-rules="' + field.name + '"]');
        Array.prototype.forEach.call(lists, function (list) {
            Array.prototype.forEach.call(list.querySelectorAll('[data-pw-rule]'), function (row) {
                var ok = met(row.getAttribute('data-pw-rule') || '', field.value);
                row.setAttribute('data-met', ok ? 'true' : 'false');
                var state = row.querySelector('[data-pw-state]');
                if (state) state.textContent = row.getAttribute(ok ? 'data-met-text' : 'data-unmet-text') || '';
            });
        });
    });
})();
