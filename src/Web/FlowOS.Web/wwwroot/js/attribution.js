// SPDX-License-Identifier: Apache-2.0
// First-touch UTM/referrer attribution capture (docs/architecture/seo-analytics-attribution.md).
// Runs on every page load, mirroring theme.js's IIFE pattern. FIRST-TOUCH WINS: once a value is
// stored, a later visit — even with different utm_* params or a different referrer — never
// overwrites it. No PII is captured: only the five utm_* params and the referring document's
// HOST (never its full path/query, which could itself carry PII from the referring page).
//
// Persisted twice, for two different readers:
//   - localStorage, so a later page (e.g. a Blazor Server component) can read it back via
//     IJSRuntime at the moment of conversion (flowosAttribution.get()).
//   - a cookie mirror, so a plain server-side form POST (no JS/circuit involved — e.g.
//     /account/register) can read first-touch attribution straight off the request, the same
//     reason theme.js mirrors flowos-theme into a cookie for ThemeCookie.cs (#2398).
(function () {
    var STORAGE_KEY = 'flowos-attribution';
    var COOKIE_NAME = 'flowos-attribution';

    function readStored() {
        try {
            var raw = localStorage.getItem(STORAGE_KEY);
            return raw ? JSON.parse(raw) : null;
        } catch {
            return null;
        }
    }

    function referrerHost() {
        if (!document.referrer) return null;
        try {
            var referrerUrl = new URL(document.referrer);
            // Ignore same-origin referrers (in-app navigation is not an acquisition channel).
            if (referrerUrl.host === window.location.host) return null;
            return referrerUrl.host;
        } catch {
            return null;
        }
    }

    // DEC-341 item 2 (#7635) — a link FlowOS hands out already carries its mark (utm_source=qr&utm_medium=flowos …). An owner who adds
    // their own utm_* to it appends them after ours, so of a repeated parameter the LAST value is the owner's, and the owner's wins.
    function last(params, name) {
        var values = params.getAll(name);
        return values.length ? values[values.length - 1] : null;
    }

    function captureFromCurrentPage() {
        var params = new URLSearchParams(window.location.search);
        var value = {
            utmSource: last(params, 'utm_source'),
            utmMedium: last(params, 'utm_medium'),
            utmCampaign: last(params, 'utm_campaign'),
            utmTerm: last(params, 'utm_term'),
            utmContent: last(params, 'utm_content'),
            // The booking widget's hand-off names the studio's site here (#7263): FlowOS pages send no
            // referrer, so the frame cannot be one. A real cross-site referrer still wins.
            referrerHost: referrerHost() || params.get('fos_ref')
        };

        var hasAny = Object.keys(value).some(function (k) { return value[k]; });
        return hasAny ? value : null;
    }

    function persist(value) {
        try {
            localStorage.setItem(STORAGE_KEY, JSON.stringify(value));
        } catch {
            // Storage unavailable (private mode / quota) — fall through to the cookie mirror only.
        }
        writeCookie(value);
    }

    function writeCookie(value) {
        document.cookie = COOKIE_NAME + '=' + encodeURIComponent(JSON.stringify(value)) +
            '; Path=/; Max-Age=15552000; SameSite=Lax';
    }

    function hasCookie() {
        return document.cookie.split('; ').some(function (c) { return c.indexOf(COOKIE_NAME + '=') === 0; });
    }

    var stored = readStored();
    if (!stored) {
        var captured = captureFromCurrentPage();
        if (captured) {
            stored = captured;
            persist(stored);
        }
    } else if (!hasCookie()) {
        // The mirror can be lost while the first touch survives (cookies cleared, or the cookie outlived
        // its Max-Age). A server-side reader then sees a visitor from nowhere, so it is restored (#7265).
        writeCookie(stored);
    }

    window.flowosAttribution = {
        // Returns the first-touch attribution captured for this visitor, or null.
        get: function () {
            return stored;
        }
    };
})();
