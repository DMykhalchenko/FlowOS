// SPDX-License-Identifier: Apache-2.0
// #3519 — Places Autocomplete for the Studio Settings address row.
//
// This module is a THIN CLIENT to Google and owns no UI: it listens to the address input, asks Google
// for predictions, and hands them to .NET, which renders them as canon .ssb-opt rows. Google's own
// Autocomplete widget (the .pac-container dropdown) is deliberately NOT used — it attaches itself to
// document.body with Google's stylesheet and would be the single unstyled control on a surface whose
// §2 law is that the menu ITEMS carry canon styling (the same reason the timezone select is not a
// native <select>).
//
// It also listens on 'input' rather than letting Blazor see every keystroke: FlowLineField binds on
// 'change' on purpose, because per-keystroke round-trips on Blazor Server reset the box to the lagging
// parent value mid-typing and drop characters. So the typed value stays browser-owned; only the
// prediction list crosses to .NET, and only after the debounce below.

const DEBOUNCE_MS = 300;
const MIN_QUERY_LENGTH = 3;

let placesLibrary = null;
let loaderPromise = null;

// The Maps JS API is loaded with a plain script tag rather than Google's inline bootstrap snippet —
// the CSP forbids inline script, and the snippet is only a convenience wrapper over this.
function loadMapsApi(apiKey) {
    if (loaderPromise) return loaderPromise;

    loaderPromise = new Promise((resolve, reject) => {
        if (window.google && window.google.maps && window.google.maps.importLibrary) {
            resolve();
            return;
        }

        const script = document.createElement('script');
        script.src = 'https://maps.googleapis.com/maps/api/js'
            + '?key=' + encodeURIComponent(apiKey)
            + '&loading=async&v=weekly&libraries=places';
        script.async = true;
        script.onload = () => resolve();
        script.onerror = () => reject(new Error('places.loader_failed'));
        document.head.appendChild(script);
    });

    return loaderPromise;
}

async function places(apiKey) {
    if (placesLibrary) return placesLibrary;
    await loadMapsApi(apiKey);
    placesLibrary = await window.google.maps.importLibrary('places');
    return placesLibrary;
}

// Takes the row's container rather than the input itself: FlowLineField owns its own <input> and the
// id on it (the floating label's `for` target), so reaching in by element ref beats a global selector
// and leaves the field's markup contract alone.
export async function start(dotNetRef, container, apiKey) {
    const input = container ? container.querySelector('input') : null;
    if (!input || !apiKey) return null;

    let timer = null;
    let disposed = false;
    // #3886 — PER-INSTANCE, not module-level. This module is now imported by more than one field on the
    // same page (StudioSettingsBody's street row AND its city row's PlaceSuggestField); a module-level
    // token would be shared, so a selection on one field could silently retire an in-flight session the
    // OTHER field's typing started, splitting what Google bills as one session into two. One session
    // token spans a whole typing session and is retired by the selection it led to — that is what Google
    // bills as a single autocomplete session instead of per keystroke.
    let sessionToken = null;

    function newSessionToken(lib) {
        sessionToken = new lib.AutocompleteSessionToken();
        return sessionToken;
    }

    const onInput = () => {
        if (disposed) return;
        clearTimeout(timer);
        timer = setTimeout(() => query(input.value), DEBOUNCE_MS);
    };

    const query = async (text) => {
        if (disposed) return;

        if (!text || text.trim().length < MIN_QUERY_LENGTH) {
            await dotNetRef.invokeMethodAsync('OnSuggestions', []);
            return;
        }

        try {
            const lib = await places(apiKey);
            const token = sessionToken || newSessionToken(lib);
            const { suggestions } = await lib.AutocompleteSuggestion.fetchAutocompleteSuggestions({
                input: text.trim(),
                sessionToken: token
            });

            if (disposed) return;

            const items = (suggestions || [])
                .filter(s => s.placePrediction)
                .map(s => ({
                    placeId: s.placePrediction.placeId,
                    main: s.placePrediction.mainText ? s.placePrediction.mainText.text : s.placePrediction.text.text,
                    secondary: s.placePrediction.secondaryText ? s.placePrediction.secondaryText.text : ''
                }));

            await dotNetRef.invokeMethodAsync('OnSuggestions', items);
        } catch (e) {
            // A quota error, a rejected key or an offline browser must not take the settings row down:
            // the field is a plain line-field that saves what was typed, and the menu is an accelerator.
            // Report the failure so .NET can stop showing a stale list, and say nothing to the owner.
            //
            // #3534 — the console line is the whole diagnosis here, with no server-side half to fall back
            // on: this provider's SDK calls Google from the browser, so nothing about a rejected key or an
            // exhausted quota is ever visible to us. Silence made those identical to a zero-match query.
            if (!disposed) {
                console.warn('[FlowOS] address suggestions unavailable (Google Places), list cleared (the typed value is still saved):', e && e.message ? e.message : e);
                await dotNetRef.invokeMethodAsync('OnSuggestions', []);
            }
        }
    };

    input.addEventListener('input', onInput);

    // Resolves the chosen prediction to the fields the Tenant aggregate stores. Returns null when Google
    // cannot resolve it, which the caller treats as "keep what was typed, capture no coordinates" — never
    // as an error the owner has to act on. Returned from `start()` (an instance method) so it closes over
    // THIS field's own `sessionToken` — see the comment above for why that must not be module-level.
    const resolve = async (placeId, apiKey) => {
        try {
            const lib = await places(apiKey);
            const place = new lib.Place({ id: placeId });
            await place.fetchFields({ fields: ['location', 'addressComponents', 'formattedAddress'] });

            const components = place.addressComponents || [];
            const part = (type) => {
                const found = components.find(c => (c.types || []).includes(type));
                return found ? found.longText : '';
            };

            const route = part('route');
            const streetNumber = part('street_number');
            const street = route ? (streetNumber ? route + ', ' + streetNumber : route) : (place.formattedAddress || '');
            const locality = part('locality') || part('postal_town') || part('administrative_area_level_1');

            // The session ends with the selection it produced; the next keystroke opens a new one.
            sessionToken = null;

            return {
                street: street,
                locality: locality,
                latitude: place.location ? place.location.lat() : null,
                longitude: place.location ? place.location.lng() : null
            };
        } catch (e) {
            // #3534 — a failed RESOLVE returns null, which the caller reads as "keep what was typed, capture
            // no coordinates". That is a legitimate outcome for an unmatched choice, so it cannot be an error
            // to the owner; but it is also what a rejected key looks like, and only this line separates them.
            console.warn('[FlowOS] address details unavailable (Google Places), keeping the typed value without coordinates:', e && e.message ? e.message : e);
            sessionToken = null;
            return null;
        }
    };

    return {
        resolve,
        dispose: () => {
            disposed = true;
            clearTimeout(timer);
            input.removeEventListener('input', onInput);
        }
    };
}

// Blazor's diff is computed against the value IT last rendered, not the text the browser currently
// holds — the user typed without a change event, so a suggestion resolving to a string Blazor already
// believes is in the box would produce no diff and leave the half-typed text on screen. Setting it
// here makes the DOM agree with the state that was just saved, whatever the diff decides.
export function setInputValue(container, value) {
    const input = container ? container.querySelector('input') : null;
    if (input) input.value = value;
}
