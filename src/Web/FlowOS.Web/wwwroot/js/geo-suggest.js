// SPDX-License-Identifier: Apache-2.0
// #3537 — address suggestions, fetched from OUR backend instead of a third-party geocoder.
//
// This replaces photon-autocomplete.js, and the difference is the whole point: that module made the
// browser talk to photon.komoot.io directly, so komoot received the partial address text, the end user's
// IP, AND our Origin (a `fetch` in cors mode always sends it, and no client-side option removes it —
// measured over CDP, #3533/#3538). Now the browser talks only to us. The geocoder sees our server.
//
// Same shapes as both provider modules before it, because the .NET side is provider-neutral: it holds
// PlaceSuggestion and ResolvedPlace and knows nothing about who answered. What changed is the ORIGIN of
// the answer, not its shape. `start`/`setInputValue` stay module exports; `resolve` moved onto the
// object `start()` returns (#3886) — see the comment on `lastSuggestions` inside `start` for why.
//
// The response parsing that used to live here — Photon's neighbourhood-vs-city trap and its reversed
// [longitude, latitude] pair — now lives in PhotonResponseMapper.cs, server-side and unit-tested, which
// is a better home for two rules that are invisible in a response that looks fine.

const DEBOUNCE_MS = 300;
const MIN_QUERY_LENGTH = 3;

export async function start(dotNetRef, container) {
    const input = container ? container.querySelector('input') : null;
    if (!input) return null;

    let timer = null;
    let disposed = false;
    // Responses can arrive out of order — a slower earlier request must never overwrite a newer list, or
    // the menu shows suggestions for text the owner has already typed past.
    let sequence = 0;
    // #3886 — PER-INSTANCE, not module-level. This module is now imported by more than one field on the
    // same page (StudioSettingsBody's street row AND its city row's PlaceSuggestField) — dynamic imports
    // of the same URL resolve to the SAME cached module instance, so a module-level list here would be
    // shared and clobbered by whichever field queried last: typing in one field after querying the other
    // makes the OTHER field's suggestion click resolve against the wrong list and silently no-op. `resolve`
    // is returned from `start()` below instead of exported at module scope, so each field's picks read
    // only the list its OWN queries produced.
    let lastSuggestions = [];

    const query = async (text) => {
        if (disposed) return;

        if (!text || text.trim().length < MIN_QUERY_LENGTH) {
            await dotNetRef.invokeMethodAsync('OnSuggestions', []);
            return;
        }

        const mine = ++sequence;

        try {
            // Same-origin, so the cookie goes along and the endpoint can be authenticated and
            // tenant-scoped — which is exactly what stops this being an open geocoding proxy.
            const response = await fetch('/geo/suggest?q=' + encodeURIComponent(text.trim()), {
                headers: { 'Accept': 'application/json' }
            });

            if (!response.ok) throw new Error('geo.http_' + response.status);

            const body = await response.json();
            if (disposed || mine !== sequence) return;

            lastSuggestions = Array.isArray(body) ? body : [];

            await dotNetRef.invokeMethodAsync('OnSuggestions', lastSuggestions.map(s => ({
                placeId: s.placeId,
                main: s.main,
                secondary: s.secondary
            })));
        } catch (e) {
            // A rate limit, an outage or an offline browser must not take the settings row down: the field
            // is a plain line-field that saves what was typed, and the menu is an accelerator. Clear the
            // list so a stale one is never left on screen, and say nothing to the owner.
            //
            // #3534 — but SAY IT HERE TOO, and not only server-side. PhotonGeoSuggestionProvider logs the
            // geocoder's failures, which covers none of the ways this request dies before reaching it: a
            // 429 from our own rate limiter, a 403 when the caller has no tenant, a CSP block, an offline
            // browser. Those leave no server-side trace tied to this field at all, and without a line here
            // they are indistinguishable from an honest zero-match — which stays deliberately silent.
            if (!disposed && mine === sequence) {
                console.warn('[FlowOS] address suggestions unavailable, list cleared (the typed value is still saved):', e && e.message ? e.message : e);
                lastSuggestions = [];
                await dotNetRef.invokeMethodAsync('OnSuggestions', []);
            }
        }
    };

    const onInput = () => {
        if (disposed) return;
        clearTimeout(timer);
        timer = setTimeout(() => query(input.value), DEBOUNCE_MS);
    };

    // Listens on 'input' itself rather than letting Blazor see every keystroke: FlowLineField commits on
    // 'change' on purpose, because per-keystroke round-trips on Blazor Server drop characters.
    input.addEventListener('input', onInput);

    // Resolves the chosen suggestion from THIS instance's last response. Returns null when the choice can
    // no longer be matched, which the caller treats as "keep what was typed, capture no coordinates" —
    // the free-text path, never an error the owner has to act on. Returned from `start()` (an instance
    // method) rather than exported at module scope — see the `lastSuggestions` comment above for why.
    const resolve = async (placeId) => {
        const found = lastSuggestions.find(s => s.placeId === placeId);
        if (!found) return null;

        return {
            street: found.street,
            locality: found.locality,
            latitude: typeof found.latitude === 'number' ? found.latitude : null,
            longitude: typeof found.longitude === 'number' ? found.longitude : null
        };
    };

    return {
        resolve,
        dispose: () => {
            disposed = true;
            clearTimeout(timer);
            lastSuggestions = [];
            input.removeEventListener('input', onInput);
        }
    };
}

// Blazor's diff is computed against the value IT last rendered, not the text the browser currently holds —
// the user typed without a change event, so a suggestion resolving to a string Blazor already believes is
// in the box would produce no diff and leave the half-typed text on screen.
export function setInputValue(container, value) {
    const input = container ? container.querySelector('input') : null;
    if (input) input.value = value;
}
