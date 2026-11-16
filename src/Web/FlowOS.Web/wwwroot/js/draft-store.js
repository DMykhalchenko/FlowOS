// SPDX-License-Identifier: Apache-2.0
// #7505 / DEC-285 items 4-5 — drafts of typed input survive a lost circuit. A draft lives in sessionStorage (the session of the TAB) under
// the key actorId + screen + object, so another account in the same tab never sees it. Blazor never lets JS set the DOM of a bound field:
// this file only WRITES and READS; the component puts the value back in its own OnInitialized (IDraftStore).
//
// A field opts in with data-draft-key="<full key>". Its text is written on every trusted input event, synchronously, which is what lets
// circuit-reconnect.js reload a dirty screen by itself: a field marked data-draft-written has its text already in storage.
// Fields that must never reach storage are excluded by their own attributes (isExcluded) — a password, a one-time code, a payment field.
(function (root) {
    'use strict';

    var PREFIX = 'flowos.draft:';
    var PAYMENT_AUTOCOMPLETE = /^cc-/;
    var PAYMENT_NAME = /(card|cvc|cvv|cc-|iban|\bpan\b)/i;

    function isExcluded(attrs) {
        if (!attrs) return false;
        var type = String(attrs.type || '').toLowerCase();
        var autocomplete = String(attrs.autocomplete || '').toLowerCase();
        var name = String(attrs.name || '') + ' ' + String(attrs.id || '');
        return type === 'password'
            || autocomplete === 'one-time-code'
            || PAYMENT_AUTOCOMPLETE.test(autocomplete)
            || PAYMENT_NAME.test(name);
    }

    function key(actor, screen, object) {
        return PREFIX + actor + '|' + screen + '|' + object;
    }

    function store() {
        try { return root.sessionStorage || null; } catch (e) { return null; }
    }

    // True only when the text is in storage now (or there is nothing to keep): the caller may rely on it.
    function set(fullKey, value, attrs) {
        var s = store();
        if (!s || isExcluded(attrs) || String(fullKey).indexOf(PREFIX) !== 0) return false;
        try {
            if (value === null || value === undefined || value === '') s.removeItem(fullKey);
            else s.setItem(fullKey, String(value));
            return true;
        } catch (e) {
            return false;
        }
    }

    function get(fullKey) {
        var s = store();
        if (!s) return null;
        try { return s.getItem(fullKey); } catch (e) { return null; }
    }

    function remove(fullKey) {
        var s = store();
        if (!s) return true;
        try { s.removeItem(fullKey); } catch (e) { /* nothing kept, nothing to clear */ }
        return true;
    }

    function clearAll() {
        var s = store();
        if (!s) return;
        try {
            var doomed = [];
            for (var i = 0; i < s.length; i++) {
                var k = s.key(i);
                if (k && k.indexOf(PREFIX) === 0) doomed.push(k);
            }
            doomed.forEach(function (k) { s.removeItem(k); });
        } catch (e) { /* storage unavailable */ }
    }

    function attrsOf(field) {
        return { type: field.type, autocomplete: field.getAttribute && field.getAttribute('autocomplete'), name: field.name, id: field.id };
    }

    // The field's text is in storage right now — read by circuit-reconnect.js before it reloads a dirty screen.
    function isProtected(field) {
        var k = field && field.getAttribute && field.getAttribute('data-draft-key');
        return !!k && !isExcluded(attrsOf(field)) && get(k) === (field.value || null);
    }

    var doc = root.document;
    if (doc && doc.addEventListener) {
        doc.addEventListener('input', function (event) {
            var field = event.target;
            if (!event.isTrusted || !field || !field.getAttribute) return;
            var k = field.getAttribute('data-draft-key');
            if (k) set(k, field.value, attrsOf(field));
        }, true);

        // AccountEndpoints.HandleLogout redirects to /account/sign-in?signedOut=1 — the same message that clears the service worker cache.
        if (root.location && /[?&]signedOut=1(&|$)/.test(root.location.search || '')) clearAll();
    }

    root.flowosDrafts = { key: key, set: set, get: get, remove: remove, clearAll: clearAll, isExcluded: isExcluded, isProtected: isProtected };
})(typeof globalThis !== 'undefined' ? globalThis : this);
