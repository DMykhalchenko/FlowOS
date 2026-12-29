// SPDX-License-Identifier: Apache-2.0
// #13784 — a face or a logo whose file does not load shows the initials the same place shows when there is no photo. The photo says which:
// `data-initials="ОК"` on an <img> or an SVG <image>. An empty value means the initials already stand under the photo, so it only gets out of
// the way.
//
// The failed address is replaced by a drawing of the initials on a transparent ground, in the photo's own computed colour and size: the element
// stays the one Blazor drew (nothing is added or removed beside it), and the disc behind it is the component's own. A `data:` image is allowed by
// the CSP (`img-src 'self' data:`), an inline `onerror` is not. The text uses a system font, because a drawing cannot load the page's web fonts.
//
// `error` does not bubble, so the listener is in the CAPTURE phase; the sweep covers a photo that failed before this script ran.
(function (root) {
    var SELECTOR = 'img[data-initials], image[data-initials]';

    function escapeXml(text) {
        return String(text).replace(/[&<>"']/g, function (c) { return '&#' + c.charCodeAt(0) + ';'; });
    }

    function drawing(initials, look) {
        var w = look.width, h = look.height;
        var text = initials
            ? '<text x="50%" y="50%" text-anchor="middle" dominant-baseline="central" font-family="' + escapeXml(look.family)
                + '" font-size="' + look.size + '" font-weight="' + escapeXml(look.weight) + '" fill="' + escapeXml(look.color) + '">' + escapeXml(initials) + '</text>'
            : '';
        return 'data:image/svg+xml,' + encodeURIComponent(
            '<svg xmlns="http://www.w3.org/2000/svg" width="' + w + '" height="' + h + '" viewBox="0 0 ' + w + ' ' + h + '">' + text + '</svg>');
    }

    function isSvgImage(el) { return el.localName === 'image'; }

    function lookOf(el) {
        var style = root.getComputedStyle(el);
        // FlowAvatar's <image> is measured in the avatar's own 100-unit box, where the letter is 0.6 of the core (18 on 30).
        if (isSvgImage(el)) return { width: 100, height: 100, size: 60, family: 'serif', weight: '500', color: style.color };
        return {
            width: el.clientWidth || 40,
            height: el.clientHeight || 40,
            size: parseFloat(style.fontSize) || 16,
            family: style.fontFamily || 'sans-serif',
            weight: style.fontWeight || '500',
            color: style.color,
        };
    }

    function replace(el) {
        var name = isSvgImage(el) ? 'href' : 'src';
        var address = el.getAttribute(name);
        // Already the drawing (or a local preview): replacing it again could only loop.
        if (!address || address.indexOf('data:') === 0) return;
        el.removeAttribute('srcset');
        el.setAttribute(name, drawing(el.getAttribute('data-initials'), lookOf(el)));
    }

    root.flowosPhotoFallback = { drawing: drawing, replace: replace };

    if (typeof document === 'undefined') return;

    document.addEventListener('error', function (e) {
        var el = e.target;
        if (el && el.matches && el.matches(SELECTOR)) replace(el);
    }, true);

    function sweep() {
        document.querySelectorAll(SELECTOR).forEach(function (el) {
            if (isSvgImage(el)) ask(el);
            else if (el.complete && el.naturalWidth === 0) replace(el);
        });
    }

    // An SVG <image> does not say that it failed, so its address is asked again; a photo that did load answers from the browser cache.
    function ask(el) {
        var address = el.getAttribute('href');
        if (!address || address.indexOf('data:') === 0) return;
        var probe = new root.Image();
        probe.onerror = function () { if (el.getAttribute('href') === address) replace(el); };
        probe.src = address;
    }

    root.addEventListener('load', sweep);
})(typeof globalThis !== 'undefined' ? globalThis : this);
