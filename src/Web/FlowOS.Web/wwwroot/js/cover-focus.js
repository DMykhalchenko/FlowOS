// SPDX-License-Identifier: Apache-2.0
// D52-G1, DEC-424 — the cover photo is cropped around a point the owner touched (x, y in 0…1), not around its centre. A surface that shows
// the cover as a cover-fitted <img> says so with `data-cover-focus="x,y"`; this script turns that into `object-position`.
//
// It is a script and not a `style="…"` in the markup on purpose: `InlineStyleCspGuardTests` forbids inline style in a component, and the Mini
// App's CSP (`style-src 'self'`) would drop it. A property set through the CSSOM is allowed by both. The arithmetic is a pure function so
// `dotnet test` runs this very file (the DOM half below is the same thin shape as the other delegated scripts).
(function (root) {
    function clamp(v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }

    // "0.25,0.8" -> "25% 80%". Anything that is not two finite numbers is not a point: null, so the photo keeps the browser's centre.
    function position(value) {
        if (typeof value !== 'string') return null;
        var parts = value.split(',');
        if (parts.length !== 2) return null;
        var x = parseFloat(parts[0]), y = parseFloat(parts[1]);
        if (!isFinite(x) || !isFinite(y)) return null;
        return round(clamp(x) * 100) + '% ' + round(clamp(y) * 100) + '%';
    }

    function round(v) { return Math.round(v * 100) / 100; }

    function apply(img) {
        var pos = position(img.getAttribute('data-cover-focus'));
        if (pos === null) img.style.removeProperty('object-position');
        else img.style.setProperty('object-position', pos);
    }

    function applyWithin(node) {
        if (!node || node.nodeType !== 1) return;
        if (node.matches && node.matches('img[data-cover-focus]')) apply(node);
        if (node.querySelectorAll) node.querySelectorAll('img[data-cover-focus]').forEach(apply);
    }

    var api = { position: position };
    root.flowosCoverFocus = api;
    if (typeof module !== 'undefined' && module.exports) module.exports = api;

    if (typeof document === 'undefined' || typeof MutationObserver === 'undefined') return;

    // Blazor draws and redraws the images after load, so the observer, not a one-time pass, is what keeps the point on a photo that is
    // replaced or whose attribute changes.
    new MutationObserver(function (records) {
        records.forEach(function (r) {
            if (r.type === 'attributes') apply(r.target);
            else r.addedNodes.forEach(applyWithin);
        });
    }).observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['data-cover-focus'] });

    document.addEventListener('DOMContentLoaded', function () { applyWithin(document.documentElement); });
})(typeof globalThis !== 'undefined' ? globalThis : this);
