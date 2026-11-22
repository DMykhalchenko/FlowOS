// SPDX-License-Identifier: Apache-2.0
// #5322 — the door remembers the number this browser last submitted, so a returning person presses one
// key instead of retyping nine digits. Under DEC-116 (ruling 3 is DEC-117's) the number IS the account key (`UserName`), which
// makes this «remember my username» and nothing more ambitious.
//
// Entirely client-side, and that is a boundary rather than an implementation detail: a prefill sourced
// from the SERVER would answer «is this number known here» to whoever opened the page, which is the
// enumeration class the whole door is built to avoid (#5249). This stores what was TYPED, in one browser
// profile, and no lookup anywhere produces it.
//
// Delegated on document like phone-format.js, for the same reason: the auth forms have no circuit and no
// IJSRuntime to call a Blazor module from.
(function () {
    'use strict';

    var KEY = 'flowos-last-phone';

    // The door's own number field, and only it. `name` rather than the form id so the code step — which
    // renders a `Code` field instead and must never be prefilled with anything — cannot match.
    function doorField() {
        var el = document.querySelector('form#af input[type="tel"][name="PhoneNumber"]');
        return el instanceof HTMLInputElement ? el : null;
    }

    function read() {
        // Private-mode and blocked-storage browsers THROW on access rather than returning null, and a
        // door that cannot open because it could not remember a number would be a far worse defect than
        // the one this closes.
        try {
            return window.localStorage.getItem(KEY);
        } catch {
            return null;
        }
    }

    function write(value) {
        try {
            if (value) window.localStorage.setItem(KEY, value);
        } catch {
            // Ignored: remembering is a courtesy, and failing to is not a failure of the sign-in.
        }
    }

    // Only ever into a box the person has not filled. The server prefills `?phone=` after a rejected
    // submit (a number they just typed, possibly a correction of the remembered one), so a remembered
    // value must never overwrite what is already there.
    function fill() {
        var field = doorField();
        if (!field || field.value !== '') return;

        var remembered = read();
        if (remembered) field.value = remembered;
    }

    // Ordered against phone-format.js by script order in App.razor, not by luck: that module supplies
    // '+380' to an EMPTY tel field on focus, and the field is focused by a tap (it is not autofocused, #11161). Registering this
    // listener first means the remembered number is in place before the prefix would be, and the prefix
    // handler then sees a non-empty box and leaves it alone.
    document.addEventListener('focusin', function (e) {
        if (e.target instanceof HTMLInputElement && e.target === doorField()) refill();
    });

    // Submit rather than a successful sign-in, deliberately: this is the number the box last held, and
    // the browser is about to leave the page whatever the server answers. Remembering only VERIFIED
    // numbers would need the server, which is the one thing this must not involve.
    document.addEventListener('submit', function (e) {
        var form = e.target;
        if (!(form instanceof HTMLFormElement) || form.id !== 'af') return;

        var field = doorField();
        if (field) write(field.value.trim());
    });

    // The box has to be filled AFTER Blazor hydrates, and there is no event that says so — measured,
    // not assumed (#5322). SignInPage is an InteractiveServer component: the server prerenders the form,
    // `blazor.web.js` then re-renders it, and a value written into the prerendered input is gone by the
    // time anyone could see it. A first version of this module filled on DOMContentLoaded and measured
    // an EMPTY box 238ms later with the field present, the script loaded, and the number in storage —
    // three green checks around a fill that had already been thrown away.
    //
    // So the rule is not "fill once when the page is ready" but "keep an untouched empty box filled",
    // which also covers the streamed-late case without a second mechanism. It stops the moment the
    // person touches the field: after that the box is theirs, and an empty box is an answer.
    var touched = false;

    function refill() {
        if (!touched) fill();
    }

    // `keydown` as well as `input`, because clearing the box with Backspace produces an empty value —
    // and refilling what someone just deleted is the one behaviour that would make this actively
    // hostile rather than merely unhelpful.
    document.addEventListener('keydown', function (e) {
        if (e.target instanceof HTMLInputElement && e.target === doorField()) touched = true;
    });

    document.addEventListener('input', function (e) {
        if (e.target instanceof HTMLInputElement && e.target === doorField()) touched = true;
    });

    new MutationObserver(refill).observe(document.documentElement, { childList: true, subtree: true });

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', refill);
    } else {
        refill();
    }

    document.addEventListener('enhancedload', refill);
})();
