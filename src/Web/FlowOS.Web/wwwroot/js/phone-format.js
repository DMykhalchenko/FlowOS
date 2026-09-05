// SPDX-License-Identifier: Apache-2.0
// #5116 — a phone field produces the international shape itself, instead of a caption below it asking
// the person to. Delegated on document, like the toggles in app.js, so it survives Blazor
// InteractiveServer re-renders AND runs on the static-SSR auth forms, which have no circuit and no
// IJSRuntime to call at all.
//
// This rewrites the box per KEYSTROKE, which FlowLineField otherwise forbids. That rule
// (docs/ui/components/FlowLineField/spec.md, Phone variant) exists because a per-keystroke round-trip
// on Blazor Server resets the box to the lagging parent value and drops characters. Nothing here makes
// that round-trip: the value is rewritten in the browser, and the component still commits on change.
(function () {
    'use strict';

    // The country FlowOS operates in. A value the person starts with '+' is left alone, so any other
    // country code stays typable — PhoneNumber (BuildingBlocks) is deliberately country-agnostic and
    // this must not narrow it, only supply the default nobody should have to type.
    var DEFAULT_CODE = '+380';
    var COUNTRY_DIGITS = '380';
    var NATIONAL_TRUNK = '0';

    function isPhoneField(el) {
        return el instanceof HTMLInputElement && el.type === 'tel';
    }

    function digitsOf(value) {
        return value.replace(/\D/g, '');
    }

    // The shapes a Ukrainian number is actually typed in, mapped onto the one shape stored.
    //
    // The sanitizing below applies ONLY to the default code, and each rule is a fact about +380 rather
    // than a guess: a Ukrainian national number is nine digits beginning with an operator code (39, 5x,
    // 6x, 7x, 9x), so it never begins with the national trunk 0 and never begins with 380. Both spellings
    // therefore mean the person repeated something the field had already supplied — which is exactly what
    // happens when a field showing '+380' meets someone who types their number the way they say it
    // ('0 67 …') or the way they read it off a card ('380 67 …'). Without this, both silently produce a
    // longer number that PhoneNumber still accepts (it allows 8–15 digits), which is the same class of
    // silent-wrong-value defect #5116 exists to close. A number the person begins with '+' is never
    // touched by any of it.
    function sanitizeDefaultNational(nsn) {
        var previous = null;
        while (previous !== nsn) {
            previous = nsn;
            if (nsn.indexOf(COUNTRY_DIGITS) === 0)
                nsn = nsn.slice(COUNTRY_DIGITS.length);
            if (nsn.charAt(0) === NATIONAL_TRUNK)
                nsn = nsn.slice(1);
        }

        return nsn;
    }

    // A +380 national number is nine digits. Anything longer, arriving without a '+', is already an
    // international number that simply lost its plus on the way out of a chat message or a contact card —
    // supplying a country code to it would silently turn a foreign number into a well-formed Ukrainian one
    // that PhoneNumber accepts (it allows 8–15 digits), which is #5116's own defect wearing a new hat.
    var NATIONAL_LENGTH = 9;

    // #5144 — exactly nine digits is necessary but not sufficient: a Ukrainian mobile number in that
    // shape also starts with a real operator code (39, or 5x/6x/7x/9x — same set AccountPhoneKey checks
    // server-side, kept identical so the two can never disagree). Nine digits alone used to be treated as
    // Ukrainian regardless of shape, which is fine while the number is only ever a contact field but not
    // once it can become the account key: a foreign nine-digit number sharing one of these prefixes (a
    // Polish mobile, for one) still completes as if Ukrainian — a narrow, named gap, not a closed one;
    // closing it fully needs real per-country validation, which hard rule #6 forbids.
    function looksUkrainianMobile(nsn) {
        return nsn.length === NATIONAL_LENGTH &&
            (nsn.indexOf('39') === 0 || '5679'.indexOf(nsn.charAt(0)) !== -1);
    }

    function toInternational(raw) {
        var digits = digitsOf(raw);
        var typedPlus = raw.trim().charAt(0) === '+';

        if (digits === '')
            return typedPlus ? '+' : '';

        // Their own '+' with someone else's country code — theirs stands, untouched.
        if (typedPlus && digits.indexOf(COUNTRY_DIGITS) !== 0)
            return '+' + digits;

        if (digits.indexOf(COUNTRY_DIGITS) === 0)
            return DEFAULT_CODE + sanitizeDefaultNational(digits.slice(COUNTRY_DIGITS.length));

        var national = sanitizeDefaultNational(digits);

        // Too long to be a national number, and it named no country — assume the plus is what is missing,
        // not the code. This branch is only ever reached on the FIRST input event (a paste, an autofill,
        // the first keystroke into an empty box): every later keystroke sees a value that already begins
        // with '+', so nothing here can destabilise typing.
        if (national.length > NATIONAL_LENGTH)
            return '+' + digits;

        // A complete nine-digit number that doesn't look Ukrainian (#5144) gets the same treatment as
        // "too long": leave it as typed digits with a bare '+' rather than silently handing it a country
        // it never claimed. Still typing (fewer than nine digits) stays ambiguous, so the default-country
        // assumption below is harmless there and left alone.
        if (national.length === NATIONAL_LENGTH && !looksUkrainianMobile(national))
            return '+' + digits;

        return DEFAULT_CODE + national;
    }

    // Caret: counted in DIGITS, not characters, so the inserted country code doesn't drag it. When the
    // substitution changed how many digits precede the caret (it prepended a code), there is no honest
    // mapping — the end is where the person is typing anyway.
    function caretAfterDigit(value, digitIndex) {
        if (digitIndex <= 0)
            return value.length;

        var seen = 0;
        for (var i = 0; i < value.length; i++) {
            if (value[i] >= '0' && value[i] <= '9') {
                seen++;
                if (seen === digitIndex)
                    return i + 1;
            }
        }

        return value.length;
    }

    document.addEventListener('focusin', function (e) {
        if (!isPhoneField(e.target) || e.target.value !== '')
            return;

        // The format the caption used to describe, shown where it is acted on.
        e.target.value = DEFAULT_CODE;
        e.target.setSelectionRange(DEFAULT_CODE.length, DEFAULT_CODE.length);
    });

    document.addEventListener('input', function (e) {
        var input = e.target;
        if (!isPhoneField(input))
            return;

        var raw = input.value;
        var formatted = toInternational(raw);
        if (formatted === raw)
            return;

        var caret = input.selectionStart === null ? raw.length : input.selectionStart;
        var atEnd = caret === raw.length;
        var digitsBefore = digitsOf(raw.slice(0, caret)).length;

        input.value = formatted;

        var next = atEnd || digitsOf(formatted).length !== digitsOf(raw).length
            ? formatted.length
            : caretAfterDigit(formatted, digitsBefore);
        input.setSelectionRange(next, next);
    });

    // A field left holding nothing but the prefix is empty, and an optional phone must stay optional.
    // Safe against the component's own binding: `change` fires before `blur` and only when the value
    // differs from what it was at focus, so a field we prefilled and the person never touched fires no
    // change at all — clearing the box here leaves the bound value exactly as empty as it already was.
    document.addEventListener('focusout', function (e) {
        if (!isPhoneField(e.target))
            return;

        if (e.target.value === DEFAULT_CODE || e.target.value === '+')
            e.target.value = '';
    });
})();
