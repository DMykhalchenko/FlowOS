// SPDX-License-Identifier: Apache-2.0
// #6506 — AddressMapPicker's Leaflet interop. Leaflet is vendored under wwwroot/lib/leaflet (see NOTICE)
// rather than loaded from a CDN, so the app's script-src CSP directive can stay 'self'; tiles are fetched
// through our own /geo/tile proxy (OsmTileProvider.cs) rather than tile.openstreetmap.org directly, so
// img-src can stay 'self' too (ADR-0011 §3, MediaCspImgSrcGuardTests) — see SecurityHeadersMiddleware.cs.

// Kyiv centre — used only when no coordinate was passed in (a fresh pick with nothing to refine).
const DEFAULT_LAT = 50.4501;
const DEFAULT_LNG = 30.5234;
const DEFAULT_ZOOM = 13;
const PICKED_ZOOM = 16;

let loaderPromise = null;

function loadLeaflet() {
    if (loaderPromise) return loaderPromise;

    loaderPromise = new Promise((resolve, reject) => {
        if (window.L) {
            resolve(window.L);
            return;
        }

        // Absolute (site-root) paths — this module is imported from pages at varying route depths, and a
        // relative './lib/...' would resolve against the CURRENT route, not wwwroot's own root.
        const link = document.createElement('link');
        link.rel = 'stylesheet';
        link.href = '/lib/leaflet/leaflet.css';
        document.head.appendChild(link);

        const script = document.createElement('script');
        script.src = '/lib/leaflet/leaflet.js';
        script.async = true;
        script.onload = () => {
            // Leaflet derives the marker image URL from leaflet.css at load time; the stylesheet is injected
            // moments earlier and may not have applied yet, which left the marker without an icon (#6566).
            window.L.Icon.Default.imagePath = '/lib/leaflet/images/';
            resolve(window.L);
        };
        script.onerror = () => reject(new Error('leaflet failed to load'));
        document.head.appendChild(script);
    });

    return loaderPromise;
}

export async function init(mapElementId, lat, lng) {
    const L = await loadLeaflet();
    // The container is drawn by FlowSheetHost one render after the opener asks (component-canon §4d,
    // #6831), so wait for it — a few frames at most.
    let el = document.getElementById(mapElementId);
    for (let frames = 0; !el && frames < 30; frames++) {
        await new Promise(r => requestAnimationFrame(r));
        el = document.getElementById(mapElementId);
    }
    if (!el) return null;

    const hasPosition = typeof lat === 'number' && typeof lng === 'number';
    const centre = hasPosition ? [lat, lng] : [DEFAULT_LAT, DEFAULT_LNG];

    // attributionControl: false — the sheet's own markup already renders the OSM credit line (the same
    // text the address-suggestion menu shows, PlaceSuggest.OpenStreetMapCredit); Leaflet's built-in
    // corner control would just duplicate it.
    const map = L.map(el, { attributionControl: false }).setView(centre, hasPosition ? PICKED_ZOOM : DEFAULT_ZOOM);

    L.tileLayer('/geo/tile/{z}/{x}/{y}', { maxZoom: 19 }).addTo(map);

    const marker = L.marker(centre, { draggable: true }).addTo(map);

    // A tap/click elsewhere on the map moves the pin there too — dragging is not the only way to place
    // it, which matters most on a touch device where a precise drag is harder than a tap.
    map.on('click', (e) => marker.setLatLng(e.latlng));

    return {
        getPosition() {
            const position = marker.getLatLng();
            return { lat: position.lat, lng: position.lng };
        },
        dispose() {
            map.off();
            map.remove();
        },
    };
}
