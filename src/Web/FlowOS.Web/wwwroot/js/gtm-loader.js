// SPDX-License-Identifier: Apache-2.0
// Consent-gated GTM/GA4 tag layer + shared conversion-event emitter (#2636,
// docs/architecture/seo-analytics-attribution.md). Reads the consent state established by consent.js
// (#3340) and loads GTM ONLY AFTER analytics consent — so no third-party tag fires before consent
// (Consent Mode default-denied). CSP-safe: external file ('self'), no inline script; GTM itself is
// injected as a src tag from googletagmanager.com, which the CSP allows only when a container is
// configured (SecurityHeadersMiddleware).
//
// The container id is NOT hard-coded — it is read from a server-rendered <meta name="flowos-gtm-container">
// (App.razor ← Analytics:Gtm:ContainerId). Empty/absent → the whole layer no-ops (dev/base), and the
// conversion-event API stays a harmless dataLayer append that GTM picks up if/when it ever loads.
(function () {
    var container = (function () {
        var m = document.querySelector('meta[name="flowos-gtm-container"]');
        return m && m.content ? m.content.trim() : '';
    })();

    // #10029 — the kind of route this document was rendered for (marketing | app), set by App.razor from
    // AnalyticsRoutes, the one list. It goes into the dataLayer BEFORE gtm.js, so the container's first
    // evaluation already sees it: the Google tag sends page_view only for `marketing`. The server forces
    // a new document whenever the kind changes (AnalyticsBoundary), so it holds for the document's life
    // and Blazor's enhanced navigation inside the app (a History Change in GTM) finds `app` still set.
    var routeKind = (function () {
        var m = document.querySelector('meta[name="flowos-route-kind"]');
        return m && m.content ? m.content.trim() : '';
    })();

    window.dataLayer = window.dataLayer || [];
    if (container && routeKind) window.dataLayer.push({ route_kind: routeKind });
    function gtag() { window.dataLayer.push(arguments); }

    // Consent Mode: denied by default, before GTM/GA4 sees anything. wait_for_update gives a returning
    // visitor's stored grant a moment to arrive so the first pageview isn't sent denied then re-sent.
    gtag('consent', 'default', {
        analytics_storage: 'denied',
        ad_storage: 'denied',
        ad_user_data: 'denied',
        ad_personalization: 'denied',
        wait_for_update: 500
    });

    var gtmLoaded = false;

    function loadGtm() {
        if (gtmLoaded || !container) return;
        gtmLoaded = true;
        // Standard GTM bootstrap, but as an injected SRC tag (CSP 'self' forbids the inline snippet).
        window.dataLayer.push({ 'gtm.start': new Date().getTime(), event: 'gtm.js' });
        var s = document.createElement('script');
        s.async = true;
        s.src = 'https://www.googletagmanager.com/gtm.js?id=' + encodeURIComponent(container);
        document.head.appendChild(s);
    }

    // Translate FlowOS consent categories → Consent Mode signals, and load GTM the first time analytics
    // is granted. analytics → analytics_storage; marketing → the ad_* family.
    function applyConsent(state) {
        if (!state) return;
        gtag('consent', 'update', {
            analytics_storage: state.analytics ? 'granted' : 'denied',
            ad_storage: state.marketing ? 'granted' : 'denied',
            ad_user_data: state.marketing ? 'granted' : 'denied',
            ad_personalization: state.marketing ? 'granted' : 'denied'
        });
        if (state.analytics) loadGtm();
    }

    // A returning visitor may already have granted before this script ran.
    if (window.flowosConsent && typeof window.flowosConsent.get === 'function') {
        applyConsent(window.flowosConsent.get());
    }
    // And react to a live decision (consent.js dispatches this on the banner choice or a re-open save).
    window.addEventListener('flowos:consent-changed', function (e) { applyConsent(e.detail); });

    // ── Shared conversion-event emitter ───────────────────────────────────────
    // A stable, documented taxonomy (seo-analytics-attribution.md §Conversion Events). track() just
    // pushes to dataLayer: harmless if GTM never loads, delivered to GA4 (via GTM) once it does.
    window.flowosAnalytics = {
        track: function (name, params) {
            if (!name) return;
            var evt = { event: name };
            if (params) for (var k in params) if (Object.prototype.hasOwnProperty.call(params, k)) evt[k] = params[k];
            window.dataLayer.push(evt);
        }
    };

    // Declarative emission — a surface marks a conversion by rendering [data-track-event="<name>"]
    // (+ optional data-track-* params). Fires once per element (marked with data-tracked) so a Blazor
    // re-render doesn't double-count. An initial scan covers static-SSR pages; a MutationObserver covers
    // interactive Blazor states that appear after a circuit update without a page load (e.g. booking
    // success). Structural, not text-based — survives localization.
    // Shared by both triggers below: collects every data-<prefix><name> attribute on el into
    // { name: value }, skipping the marker attribute itself when it happens to share the prefix.
    function paramsFromPrefix(el, prefix, markerName) {
        var params = {};
        for (var i = 0; i < el.attributes.length; i++) {
            var a = el.attributes[i];
            if (a.name.indexOf(prefix) === 0 && a.name !== markerName) {
                params[a.name.slice(prefix.length)] = a.value;
            }
        }
        return params;
    }

    // #11958 — one rendered state is one conversion. The prerendered marker and the node the interactive circuit
    // renders in its place are two elements but ONE state, so data-tracked on the element is not enough: the key
    // is the event, its parameters and the address, once per page load. A reload or a back/forward return draws a
    // state that was already counted, so the markers present when such a load starts are recorded, not sent.
    var fired = {};
    var revisit = (function () {
        try {
            var nav = window.performance && performance.getEntriesByType && performance.getEntriesByType('navigation')[0];
            return !!nav && (nav.type === 'reload' || nav.type === 'back_forward');
        } catch { return false; }
    })();

    function emitFrom(el, silent) {
        if (!el || el.hasAttribute('data-tracked')) return;
        el.setAttribute('data-tracked', '');
        var name = el.getAttribute('data-track-event');
        var params = paramsFromPrefix(el, 'data-track-', 'data-track-event');
        var key = name + '|' + JSON.stringify(params) + '|' + window.location.pathname + window.location.search;
        if (fired[key]) return;
        fired[key] = true;
        if (silent) return;
        window.flowosAnalytics.track(name, params);
    }

    function scan(root, silent) {
        (root || document).querySelectorAll('[data-track-event]:not([data-tracked])').forEach(function (el) { emitFrom(el, silent); });
    }

    // #6275 — a THIRD trigger, for a repeatable interaction rather than a one-time state marker.
    // [data-track-event] intentionally fires once per element (a rendered state, e.g. "booking
    // succeeded") — wrong for "this tile was opened", which must count every click, including two
    // clicks on the same tile in one visit. Delegated on document (capture phase, so it still sees
    // the click even if the tile's own href/navigation stops propagation later) rather than bound
    // per-tile, so it needs no MutationObserver wiring for Blazor-rendered tiles: a new tile just
    // needs the attribute, nothing needs to notice it arrived. Never calls preventDefault — the
    // element's own href/onclick still does whatever it already does.
    document.addEventListener('click', function (e) {
        var el = e.target && e.target.closest ? e.target.closest('[data-track-click]') : null;
        if (!el) return;
        var params = paramsFromPrefix(el, 'data-track-click-', 'data-track-click');
        window.flowosAnalytics.track(el.getAttribute('data-track-click'), params);
    }, true);

    // #7608 (D40-A4) — a FOURTH trigger, for a section the visitor actually reached: [data-track-view="<name>"]
    // fires when the element crosses the middle band of the screen. Each ELEMENT is observed once (unobserved on its
    // first view), so a later change of its data-track-view-* attributes does not fire again; the key (event, params,
    // address) makes a NEW element of a state already seen — the circuit redrawing a prerendered section — no second
    // view in this page load. A render is not a view — the role screens of the landing are all rendered at once.
    // Optional data-track-view-* attributes become params. Without IntersectionObserver nothing is sent: a guess
    // would count every section of every visit.
    var viewed = {};
    var viewObserver = typeof IntersectionObserver === 'function'
        ? new IntersectionObserver(function (entries) {
            entries.forEach(function (entry) {
                if (!entry.isIntersecting) return;
                var el = entry.target;
                viewObserver.unobserve(el);
                var name = el.getAttribute('data-track-view');
                var params = paramsFromPrefix(el, 'data-track-view-', 'data-track-view');
                var key = name + '|' + JSON.stringify(params) + '|' + window.location.pathname + window.location.search;
                if (viewed[key]) return;
                viewed[key] = true;
                window.flowosAnalytics.track(name, params);
            });
        }, { rootMargin: '-35% 0px -35% 0px', threshold: 0 })
        : null;

    function watchViews(root) {
        if (!viewObserver || !root) return;
        if (root.matches && root.matches('[data-track-view]:not([data-track-watched])')) watch(root);
        if (root.querySelectorAll) root.querySelectorAll('[data-track-view]:not([data-track-watched])').forEach(watch);
        function watch(el) { el.setAttribute('data-track-watched', ''); viewObserver.observe(el); }
    }

    // Route-agnostic one-shot for server-side redirects that can't render a marker on the landing page
    // (e.g. registration → the disciplines gate, a shared page): ?fos_evt=<name> fires once and is
    // stripped from the URL so a refresh never re-fires it.
    function emitFromUrl() {
        try {
            var url = new URL(window.location.href);
            var evt = url.searchParams.get('fos_evt');
            if (!evt) return;
            // #6673 — event parameters ride beside it as fos_ep_<param> and are stripped with it
            // (signup_complete's `intent`).
            var params = {};
            Array.from(url.searchParams.keys()).forEach(function (key) {
                if (key.indexOf('fos_ep_') !== 0) return;
                params[key.substring('fos_ep_'.length)] = url.searchParams.get(key);
                url.searchParams.delete(key);
            });
            window.flowosAnalytics.track(evt, params);
            url.searchParams.delete('fos_evt');
            window.history.replaceState(window.history.state, '', url.toString());
        } catch { /* URL/history unsupported — skip */ }
    }

    function init() {
        // The address first: a marker is keyed by the address it was seen on, and ?fos_evt= is stripped from it. Scanning before
        // the strip keyed the prerendered /bring-flowos?done=1 marker under the address WITH fos_evt and the circuit's redraw
        // under the stripped one, and generate_lead counted twice (#7608, measured on staging 2026-12-10).
        emitFromUrl();
        scan(document, revisit);
        watchViews(document);
        // #5661 — attributes: true / attributeFilter, in addition to the original childList-only watch.
        // A marker that only exists once the interactive circuit is up (rendered from OnAfterRender's
        // first-render callback, so it's absent from the prerendered HTML entirely — see BookingPage.razor
        // / StudioClassesPage.razor etc.) lands on an EXISTING node as a plain attribute addition, not a
        // node swap: childList alone never saw it.
        var obs = new MutationObserver(function (mutations) {
            for (var i = 0; i < mutations.length; i++) {
                var m = mutations[i];
                if (m.type === 'attributes') {
                    if (m.target.nodeType === 1 && m.target.hasAttribute('data-track-event')) emitFrom(m.target);
                    continue;
                }
                var added = m.addedNodes;
                for (var j = 0; j < added.length; j++) {
                    var node = added[j];
                    if (node.nodeType !== 1) continue;
                    if (node.matches && node.matches('[data-track-event]')) emitFrom(node);
                    if (node.querySelectorAll) scan(node);
                    watchViews(node);
                }
            }
        });
        obs.observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['data-track-event'] });
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }
})();
