// #3529 — keyless address suggestions via Photon (komoot's open-source geocoder over OpenStreetMap).
//
// Exports the SAME three functions as places-autocomplete.js (start / resolve / setInputValue) with the
// same shapes, because the .NET side is provider-neutral: it holds PlaceSuggestion and ResolvedPlace and
// knows nothing about who answered. Swapping providers is a config change, not a component change.
//
// Why this is not merely "the free one": Photon is a plain fetch against a JSON endpoint, not a
// third-party SDK loaded into our origin. So it needs connect-src ONLY — script-src stays closed, which
// is strictly stronger than the Google path (#3519), where a Google-served script executes here.
//
// This fetch leaves the user's browser, so komoot receives the partial address text AND the user's IP —
// a disclosure we cannot mask from here. That it is the default was an owner ruling (#3533, DEC-074), and
// the recipient is named in docs/architecture/privacy-and-compliance.md → Third-Party Data Recipients.
// Changing WHAT is sent below (a lang, a session id, a location bias) changes that disclosure: update it.
//
// Same two constraints as the Google module, for the same reasons: it listens on 'input' itself rather
// than letting Blazor see every keystroke (FlowLineField commits on 'change' on purpose — per-keystroke
// round-trips on Blazor Server drop characters), and it owns no UI, so the menu stays canon .ssb-opt rows.

const DEBOUNCE_MS = 300;
const MIN_QUERY_LENGTH = 3;
const LIMIT = 5;

// Photon answers the whole query in ONE response — coordinates included — so unlike Google there is no
// second "fetch the details of the chosen place" call. The features are held here and resolved by index,
// which is why `resolve` below performs no network request at all.
let lastFeatures = [];

// No `lang` parameter is sent on purpose. Photon's public instance supports only a small set of
// languages, and Ukrainian is not among them; omitting it returns each place's LOCAL name, which for
// Ukrainian addresses is exactly what the owner expects to see. Asking for a language we cannot get
// would trade correct local names for an error.
function buildUrl(baseUrl, text) {
    const base = baseUrl.replace(/\/+$/, '');
    return base + '/api?q=' + encodeURIComponent(text) + '&limit=' + LIMIT;
}

// A Photon feature carries its parts separately; #3519's canon stores a street line and a city line.
// Compose the street the same way the Google path did (route, then house number) so a studio sees the
// same shape whichever provider answered.
function toStreet(props) {
    const street = props.street || '';
    const houseNumber = props.housenumber || '';

    if (street && houseNumber) return street + ', ' + houseNumber;
    if (street) return street;

    // A named place (a venue, a landmark) has no street of its own — its name IS the address line.
    return props.name || '';
}

// NOT props.locality — Photon has a field by that name and it is a NEIGHBOURHOOD, not the city. The
// live response for вул. Юрківська 28 returns locality "Плоське" alongside city "Київ", so reading the
// obvious-looking field would file every Kyiv studio under its microdistrict, plausibly and wrongly.
function toLocality(props) {
    return props.city || props.town || props.village || props.county || props.state || '';
}

// The secondary line is what tells two identical street names apart, so it must carry the wider
// context rather than repeat the street.
function toSecondary(props) {
    const parts = [toLocality(props), props.country].filter(p => p);
    return parts.join(', ');
}

export async function start(dotNetRef, container, apiKey, baseUrl) {
    const input = container ? container.querySelector('input') : null;
    if (!input || !baseUrl) return null;

    let timer = null;
    let disposed = false;
    // Responses can arrive out of order — a slower earlier request must never overwrite a newer list,
    // or the menu shows suggestions for text the owner has already typed past.
    let sequence = 0;

    const query = async (text) => {
        if (disposed) return;

        if (!text || text.trim().length < MIN_QUERY_LENGTH) {
            await dotNetRef.invokeMethodAsync('OnSuggestions', []);
            return;
        }

        const mine = ++sequence;

        try {
            const response = await fetch(buildUrl(baseUrl, text.trim()), {
                // The endpoint is public and anonymous; sending credentials would be pointless and
                // would leak cookies to a third-party host.
                credentials: 'omit',
                // Belt to the site-wide brace, and NOT the thing keeping our host out of the request.
                // Measured over CDP against photon.komoot.io on the real settings page: with and
                // without this line the wire headers carried `Origin: <our host>` identically, and no
                // Referer either way. The Referer is already suppressed for the whole site by
                // SecurityHeadersMiddleware's `Referrer-Policy: no-referrer` — so edit THAT line and
                // this disclosure changes, silently, while a reader of this file sees no difference.
                // `Origin` is a different header with no such switch: a `fetch` in cors mode always
                // sends it and no client-side option removes it. Only the backend proxy (#3537) does,
                // together with the user's IP. See privacy-and-compliance.md → Third-Party Data
                // Recipients before changing any of this.
                referrerPolicy: 'no-referrer',
                headers: { 'Accept': 'application/json' }
            });

            if (!response.ok) throw new Error('photon.http_' + response.status);

            const body = await response.json();
            if (disposed || mine !== sequence) return;

            lastFeatures = (body.features || []).filter(f => f && f.properties);

            const items = lastFeatures.map((feature, index) => ({
                placeId: 'photon-' + index,
                main: toStreet(feature.properties),
                secondary: toSecondary(feature.properties)
            })).filter(item => item.main);

            await dotNetRef.invokeMethodAsync('OnSuggestions', items);
        } catch (e) {
            // A rate limit, an outage or an offline browser must not take the settings row down: the
            // field is a plain line-field that saves what was typed, and the menu is an accelerator.
            // Clear the list so a stale one is never left on screen, and say nothing to the owner.
            if (!disposed && mine === sequence) {
                lastFeatures = [];
                await dotNetRef.invokeMethodAsync('OnSuggestions', []);
            }
        }
    };

    const onInput = () => {
        if (disposed) return;
        clearTimeout(timer);
        timer = setTimeout(() => query(input.value), DEBOUNCE_MS);
    };

    input.addEventListener('input', onInput);

    return {
        dispose: () => {
            disposed = true;
            clearTimeout(timer);
            lastFeatures = [];
            input.removeEventListener('input', onInput);
        }
    };
}

// Resolves the chosen suggestion from the response it came in. Returns null when the choice can no
// longer be matched, which the caller treats as "keep what was typed, capture no coordinates" — the
// free-text path, never an error the owner has to act on.
export async function resolve(placeId) {
    const index = Number.parseInt(String(placeId).replace('photon-', ''), 10);
    const feature = Number.isInteger(index) ? lastFeatures[index] : null;
    if (!feature) return null;

    // GeoJSON orders coordinates [longitude, latitude] — the reverse of how they are stored and of how
    // everyone says them out loud. Reading this pair backwards puts the studio in the wrong hemisphere
    // and nothing downstream would notice, since both values are plausible numbers.
    const coordinates = feature.geometry && feature.geometry.coordinates;
    const longitude = Array.isArray(coordinates) ? coordinates[0] : null;
    const latitude = Array.isArray(coordinates) ? coordinates[1] : null;

    return {
        street: toStreet(feature.properties),
        locality: toLocality(feature.properties),
        latitude: typeof latitude === 'number' ? latitude : null,
        longitude: typeof longitude === 'number' ? longitude : null
    };
}

// Blazor's diff is computed against the value IT last rendered, not the text the browser currently
// holds — the user typed without a change event, so a suggestion resolving to a string Blazor already
// believes is in the box would produce no diff and leave the half-typed text on screen.
export function setInputValue(container, value) {
    const input = container ? container.querySelector('input') : null;
    if (input) input.value = value;
}
