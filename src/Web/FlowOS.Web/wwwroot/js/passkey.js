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

    // ---- wiring ------------------------------------------------------------------------------------

    var conditionalAbort = null;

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

            assert('conditional', conditionalAbort.signal, returnUrl).catch(function () {
                // Swallowed on purpose. An aborted or declined conditional ceremony is the ordinary case
                // — the person typed their number instead — and it is not a failure of anything.
            });
        }).catch(function () { /* see above */ });
    }

    function onClick(event) {
        var trigger = event.target instanceof Element ? event.target.closest('[data-passkey]') : null;
        if (!trigger) return;

        var action = trigger.getAttribute('data-passkey');
        if (action === 'sign-in') {
            event.preventDefault();
            if (!supported()) return;
            assert(undefined, undefined, trigger.getAttribute('data-return-url')).catch(function () {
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
                if (ok) w.location.reload();
            }).catch(function () {
                trigger.removeAttribute('data-busy');
            });
        }
    }

    // DEC-156 — the door's lead row names the ACTION the person will do. On an iPhone or iPad that is Face ID;
    // everywhere else (an Android phone, a Mac's Touch ID, a PC's Hello) the honest word is the generic
    // fingerprint-or-PIN the markup already carries. Applied only to a row that supplies a Face ID label, so
    // every other `data-passkey` control keeps its own text.
    function labelForPlatform() {
        // iPadOS 13+ reports a Macintosh user agent, so an iPad is told apart from a Mac by its touch points.
        var nav = w.navigator;
        var apple = /iPhone|iPad|iPod/.test(nav.userAgent || '')
            || (nav.platform === 'MacIntel' && nav.maxTouchPoints > 1);
        if (!apple) return;
        document.querySelectorAll('[data-label-face-id]').forEach(function (el) {
            var label = el.querySelector('[data-passkey-label]');
            var wanted = el.getAttribute('data-label-face-id');
            // Guarded on a change: revealTriggers runs from the MutationObserver below, and writing
            // textContent is itself a childList mutation — an unconditional write re-fires the observer
            // forever and freezes the page (found with a stubbed WebAuthn on the dev server, #6882).
            if (label && label.textContent !== wanted) label.textContent = wanted;
        });
    }

    // Hidden wherever WebAuthn is absent rather than shown-and-broken: a control that cannot work is
    // worse than an absent one, and this is the only place that can tell the difference.
    function revealTriggers() {
        if (!supported()) return;
        document.querySelectorAll('[data-passkey-optional]').forEach(function (el) {
            el.removeAttribute('hidden');
        });
        labelForPlatform();
    }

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
