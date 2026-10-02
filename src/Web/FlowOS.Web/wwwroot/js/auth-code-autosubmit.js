// SPDX-License-Identifier: Apache-2.0
// #6913 / DEC-158 — the code step submits itself on the sixth digit, so a person who types or autofills
// the code is not left hunting for the key.
//
// Safe for the attempt counter (PhoneVerificationCode.MaxAttempts = 5) because it fires only on the
// GROWTH of the field from fewer than six digits to six: that is the one moment a manual submit was
// about to follow anyway. Correcting a digit inside a full code changes the value but not its length,
// so it never re-fires, and the form is locked after the first submit so a double input event (paste
// plus autofill) costs one attempt, not two. The in-flow key stays, so a wrong code can be retried by hand.
//
// Delegated on document like phone-format.js: the auth forms have no circuit and no IJSRuntime.
(function () {
    'use strict';

    var LENGTH = 6;
    var previous = 0;

    function codeField(target) {
        return target instanceof HTMLInputElement && target.name === 'Code' && target.form && target.form.id === 'af'
            ? target
            : null;
    }

    document.addEventListener('input', function (e) {
        var field = codeField(e.target);
        if (!field) return;

        var digits = field.value.replace(/\D/g, '');
        var grewToFull = digits.length === LENGTH && previous < LENGTH;
        previous = digits.length;

        if (!grewToFull || field.form.dataset.autosubmitted === 'true') return;
        field.form.dataset.autosubmitted = 'true';
        field.form.requestSubmit();
    });
})();
