// SPDX-License-Identifier: Apache-2.0
// #5325 — the browser half of the passkey ceremonies. Face ID / Touch ID / Windows Hello reach the
// server through exactly two WebAuthn calls, and the whole of this file is those two calls plus the
// base64url the WebAuthn API refuses to do for you.
//
// Plain script and not a Blazor module, like phone-format.js and auth-phone-memory.js next to it: the
// auth forms are static-rendered and have no circuit, so there is no IJSRuntime here to call.
//
// Two things are deliberately NOT here. There is no fallback that fakes a passkey when WebAuthn is
// missing — an authenticator that cannot be reached must look absent, never like a failed sign-in. And
// there is no error text: a failed assertion says the same nothing the phone door says (#5249), because
// "this device holds no passkey for this account" and "this account does not exist" must not be
// distinguishable from outside.
(function () {
    'use strict';

    var w = window;

    // `navigator.credentials.get` exists in every modern browser; PublicKeyCredential does not exist at
    // all where WebAuthn is absent, which is the honest test. Everything in this file no-ops without it.
    function supported() {
        return !!(w.PublicKeyCredential && w.navigator && w.navigator.credentials);
    }

    function b64urlToBuffer(value) {
        var padded = value.replace(/-/g, '+').replace(/_/g, '/');
        while (padded.length % 4) padded += '=';
        var raw = w.atob(padded);
        var bytes = new Uint8Array(raw.length);
        for (var i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i);
        return bytes.buffer;
    }

    function bufferToB64url(buffer) {
        var bytes = new Uint8Array(buffer);
        var binary = '';
        for (var i = 0; i < bytes.length; i++) binary += String.fromCharCode(bytes[i]);
        return w.btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
    }

    // The server speaks the WebAuthn JSON serialization (base64url strings); the browser API wants
    // ArrayBuffers in those same places. This walks the fields the spec says are binary and nothing else
    // — a blanket "decode every string" would corrupt `rp.id`, `user.name` and the transports list.
    function decodeCreationOptions(options) {
        options.challenge = b64urlToBuffer(options.challenge);
        options.user.id = b64urlToBuffer(options.user.id);
        (options.excludeCredentials || []).forEach(function (c) { c.id = b64urlToBuffer(c.id); });
        return options;
    }

    function decodeRequestOptions(options) {
        options.challenge = b64urlToBuffer(options.challenge);
        (options.allowCredentials || []).forEach(function (c) { c.id = b64urlToBuffer(c.id); });
        return options;
    }

    function encodeAttestation(credential) {
        return {
            id: credential.id,
            rawId: bufferToB64url(credential.rawId),
            type: credential.type,
            // Present only for a platform authenticator; the server reads it to know whether the passkey
            // lives on this device or in a synced keychain, which is what decides whether losing the
            // device loses the passkey.
            authenticatorAttachment: credential.authenticatorAttachment || null,
            clientExtensionResults: credential.getClientExtensionResults(),
            response: {
                clientDataJSON: bufferToB64url(credential.response.clientDataJSON),
                attestationObject: bufferToB64url(credential.response.attestationObject),
                transports: credential.response.getTransports ? credential.response.getTransports() : []
            }
        };
    }

    function encodeAssertion(credential) {
        return {
            id: credential.id,
            rawId: bufferToB64url(credential.rawId),
            type: credential.type,
            authenticatorAttachment: credential.authenticatorAttachment || null,
            clientExtensionResults: credential.getClientExtensionResults(),
            response: {
                clientDataJSON: bufferToB64url(credential.response.clientDataJSON),
                authenticatorData: bufferToB64url(credential.response.authenticatorData),
                signature: bufferToB64url(credential.response.signature),
                userHandle: credential.response.userHandle ? bufferToB64url(credential.response.userHandle) : null
            }
        };
    }

    function postJson(url, body) {
        return w.fetch(url, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            credentials: 'same-origin',
            body: JSON.stringify(body)
        });
    }

    function fetchOptions(url) {
        return w.fetch(url, { method: 'POST', credentials: 'same-origin' }).then(function (r) {
            if (!r.ok) throw new Error('options');
            return r.json();
        });
    }

    // ---- sign in -----------------------------------------------------------------------------------

    // `mediation` is the only difference between the two ways in, and it is a big one:
    //   'conditional' — the browser offers the passkey INSIDE the number field's autofill, so the door
    //                   stays one field and nothing appears unless a passkey actually exists here.
    //   undefined     — the modal picker, for the explicit «увійти ключем доступу» row in the sheet.
    function assert(mediation, signal, returnUrl) {
        return fetchOptions('/account/passkey/request-options')
            .then(function (options) {
                return w.navigator.credentials.get({
                    publicKey: decodeRequestOptions(options),
                    mediation: mediation,
                    signal: signal
                });
            })
            .then(function (credential) {
                if (!credential) return null;
                return postJson('/account/passkey/assert', {
                    credentialJson: JSON.stringify(encodeAssertion(credential)),
                    returnUrl: returnUrl || null
                });
            })
            .then(function (response) {
                if (!response || !response.ok) return false;
                return response.json().then(function (result) {
                    if (!result.succeeded) return false;
                    rememberPasskey();
                    // A full navigation, not a client-side route change: the auth cookie has just changed
                    // identity, and every rendered circuit on this page belongs to the anonymous one.
                    w.location.assign(result.returnUrl || '/');
                    return true;
                });
            });
    }

    // ---- register ----------------------------------------------------------------------------------

    function register(name) {
        return fetchOptions('/account/passkey/creation-options')
            .then(function (options) {
                return w.navigator.credentials.create({ publicKey: decodeCreationOptions(options) });
            })
            .then(function (credential) {
                if (!credential) return false;
                return postJson('/account/passkey/register', {
                    credentialJson: JSON.stringify(encodeAttestation(credential)),
                    name: name || null
                }).then(function (response) {
                    return response.ok ? response.json().then(function (r) { return r.succeeded; }) : false;
                });
            });
    }

    var PASSKEY_MARK = 'flowos.passkey';

    function rememberPasskey() {
        try { w.localStorage.setItem(PASSKEY_MARK, '1'); } catch { /* storage blocked: the screen keeps its plain order */ }
    }

    function hasPasskey() {
        try { return w.localStorage.getItem(PASSKEY_MARK) === '1'; } catch { return false; }
    }

    // ---- wiring ------------------------------------------------------------------------------------

    var conditionalAbort = null;
    // The conditional ceremony's own promise (it never rejects: startConditional swallows its refusals). Kept so a
    // modal ceremony can wait for the browser to have really let go of the first one (#11167).
    var conditionalDone = null;

    // Aborting a conditional `credentials.get` is ASYNCHRONOUS in the browser: `abort()` returns at once, and the
    // request is gone only when the aborted promise has settled. Chrome on Android refuses a second `credentials.get`
    // while the first is still being torn down (the modal one fails with «a request is already pending» and the door's
    // key looked dead — #11167); desktop Chrome and Safari tolerate it, which is why only a phone showed it. So whoever
    // wants a ceremony of its own stops the conditional one through this and starts after the returned promise. The wait
    // is bounded: a promise that never settles must not leave the key dead.
    var STOP_WAIT_MS = 1500;

    function stopConditional() {
        if (!conditionalAbort) return Promise.resolve();

        var done = conditionalDone || Promise.resolve();
        conditionalAbort.abort();
        conditionalAbort = null;
        conditionalDone = null;

        return Promise.race([done, new Promise(function (resolve) { w.setTimeout(resolve, STOP_WAIT_MS); })]);
    }

    // Conditional UI needs BOTH: the browser must support it, and the page must carry an input whose
    // autocomplete names `webauthn`. The door's phone field does (SignInPage.razor) — which is why this
    // adds no second field and no visible control: where there is no passkey, nothing happens at all.
    function startConditional() {
        if (!supported() || !w.PublicKeyCredential.isConditionalMediationAvailable) return;
        if (!document.querySelector('input[autocomplete~="webauthn"]')) return;

        w.PublicKeyCredential.isConditionalMediationAvailable().then(function (available) {
            if (!available) return;

            // A conditional request lives as long as the page does. Aborting the previous one before
            // starting another is what keeps a Blazor enhanced-navigation back onto this route from
            // stacking a second live ceremony on the same field.
            if (conditionalAbort) conditionalAbort.abort();
            conditionalAbort = new AbortController();

            var form = document.querySelector('form#af');
            var returnUrl = form ? (form.querySelector('input[name="ReturnUrl"]') || {}).value : null;

            conditionalDone = assert('conditional', conditionalAbort.signal, returnUrl).catch(function () {
                // Swallowed on purpose. An aborted or declined conditional ceremony is the ordinary case
                // — the person typed their number instead — and it is not a failure of anything.
            });
        }).catch(function () { /* see above */ });
    }

    // DEC-157 — the door's one «Вхід» key. Wherever WebAuthn exists and nothing was TYPED in the number field
    // during this visit, it starts the ceremony (owner: make signing in as simple as possible — passkey first,
    // on every device that can, whether or not this browser has used one); in every other case it does nothing here and the
    // form submits the phone path as always. "Typed" is an input event, not a non-empty value: the field is
    // prefilled from auth-phone-memory.js for a returning person, and that prefill is exactly who the passkey
    // is for. A cancelled or refused ceremony sends nothing (an SMS costs money and the person has not asked
    // for one): the number field takes focus and the next press is the phone path.
    function onDoorKey(event) {
        var key = event.target instanceof Element ? event.target.closest('[data-passkey-key]') : null;
        if (!key || !supported()) return false;

        var form = document.querySelector('form#af');
        var field = form ? form.querySelector('input[name="PhoneNumber"]') : null;
        if (field && (field.getAttribute('data-typed') || field.getAttribute('data-passkey-declined'))) return false;
        // A rejected attempt comes back as ?phone=…&error=… with the number the person JUST entered prefilled by
        // the server: that is typing, not memory, and the retry is theirs to make by number.
        if (/[?&](phone|error)=/.test(w.location.search)) return false;

        event.preventDefault();
        if (key.getAttribute('data-busy')) return true;
        key.setAttribute('data-busy', 'true');
        // The page's conditional request is still pending; two live ceremonies on one page are browser-defined
        // (Chrome on Android rejects the second), so the modal one starts from a clean slate — after the browser
        // has really let go of the first (stopConditional, #11167).
        function declined() {
            key.removeAttribute('data-busy');
            if (field) { field.setAttribute('data-passkey-declined', 'true'); field.focus(); }
        }
        stopConditional().then(function () {
            return assert(undefined, undefined, key.getAttribute('data-return-url'));
        }).then(function (ok) {
            // A successful sign-in navigates away; if the navigation is blocked the key must not stay dead.
            key.removeAttribute('data-busy');
            if (!ok) declined();
        }).catch(declined);
        return true;
    }

    function onClick(event) {
        if (onDoorKey(event)) return;

        var trigger = event.target instanceof Element ? event.target.closest('[data-passkey]') : null;
        if (!trigger) return;

        var action = trigger.getAttribute('data-passkey');
        if (action === 'sign-in') {
            event.preventDefault();
            if (!supported()) return;
            stopConditional().then(function () {
                return assert(undefined, undefined, trigger.getAttribute('data-return-url'));
            }).catch(function () {
                trigger.removeAttribute('data-busy');
            });
            return;
        }

        if (action === 'register') {
            event.preventDefault();
            if (!supported()) return;
            trigger.setAttribute('data-busy', 'true');
            register(trigger.getAttribute('data-passkey-name')).then(function (ok) {
                trigger.removeAttribute('data-busy');
                // The list of registered passkeys is server-rendered, so a reload is what shows the new
                // row. Nothing to reconcile client-side, and nothing to get out of step.
                if (!ok) return;
                rememberPasskey();
                // The sign-in offer stays on screen and says «Готово» (PasskeyPrompt); a reload would drop it.
                if (trigger.hasAttribute('data-passkey-stay')) w.dispatchEvent(new CustomEvent('flowos:passkey-added'));
                else w.location.reload();
            }).catch(function () {
                trigger.removeAttribute('data-busy');
            });
        }
    }

    // Hidden wherever WebAuthn is absent rather than shown-and-broken: a control that cannot work is
    // worse than an absent one, and this is the only place that can tell the difference.
    function revealTriggers() {
        if (!supported()) return;
        // #7363 (board WelcomePasskey) — this browser has signed in with, or registered, a passkey before: the phone's
        // choice screen leads with «Увійти за Face ID». A marker on this device only; nothing about it reaches the server.
        if (hasPasskey()) {
            document.querySelectorAll('.auth-welcome').forEach(function (el) { el.setAttribute('data-has-passkey', ''); });
        }
        document.querySelectorAll('[data-passkey-optional]').forEach(function (el) {
            el.removeAttribute('hidden');
        });
    }

    document.addEventListener('input', function (event) {
        var t = event.target;
        if (t instanceof Element && t.matches('form#af input[name="PhoneNumber"]')) t.setAttribute('data-typed', 'true');
    });
    document.addEventListener('click', onClick);
    document.addEventListener('DOMContentLoaded', function () { revealTriggers(); startConditional(); });
    // Blazor's enhanced navigation swaps the DOM without a new document, so DOMContentLoaded fires once
    // for a session that visits the door several times.
    document.addEventListener('enhancedload', function () { revealTriggers(); startConditional(); });

    if (document.readyState !== 'loading') { revealTriggers(); startConditional(); }

    // AND AGAIN WHENEVER THE DOM CHANGES, because the settings body is rendered by a Blazor CIRCUIT after
    // its own async load — the passkey control does not exist at DOMContentLoaded, at `enhancedload`, or
    // at any moment this file could name in advance. Measured live: without this the «Додати ключ доступу»
    // button stayed `hidden` forever on a browser that fully supports WebAuthn, which is
    // indistinguishable from a browser that does not have it — the exact reading the reveal exists to
    // avoid. The observer is the only thing that can be right about a control whose arrival is decided
    // elsewhere.
    if (window.MutationObserver) {
        new MutationObserver(function () { revealTriggers(); })
            .observe(document.documentElement, { childList: true, subtree: true });
    }
})();
