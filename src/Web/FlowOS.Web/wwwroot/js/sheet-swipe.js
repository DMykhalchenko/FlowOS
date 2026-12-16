// SPDX-License-Identifier: Apache-2.0
// Sheet swipe-to-close — component-canon §4d (#6831), first built for the launcher (#6368). The
// module decides LOCALLY whether a gesture is a close and then calls .NET exactly once; it never
// reports a position, so a swipe costs one circuit round-trip, the same as a tap on ✕.
//
// A close is a dominantly-downward drag of at least CLOSE px (D52-K18) that either started on the grab
// handle / head, or started on content where EVERY scroller between the finger and the sheet is at its
// top — and during which nothing scrolled. A scroll never closes a sheet. A gesture that starts on a
// switch, a swipe row (D15-W) or a field is never a close.
//
// Touch uses touch events, not pointer events: the sheet scrolls (overflow-y: auto), so a vertical
// touch drag hands the gesture to the browser's scroller, which fires pointercancel and never
// pointerup — a pointer-only recogniser would never see the end of a finger swipe. The mouse has no
// such hand-off, so it keeps pointer events.
const bound = new WeakMap();

const CLOSE = 60; // px of downward travel before a drag is a close rather than a tap or a nudge
const RAISE = 40; // px of upward travel on the handle that pulls a sheet whose content overflows up to the full screen (#7603, D39-G2, board MotionSheetFull)

// What a vertical drag that ended on the sheet does. From the handle or head only an UPWARD drag raises (a scroll must never raise a sheet), and only a sheet whose content
// does not fit; a downward drag first brings a raised sheet back to its usual height and only the next one closes it. Pure, so it is tested without a DOM.
export function verdict(dx, dy, raised, overflows, fromHead) {
    if (Math.abs(dy) <= Math.abs(dx)) return null;
    if (dy >= CLOSE) return raised ? 'lower' : 'close';
    if (dy <= -RAISE && fromHead && overflows && !raised) return 'raise';
    return null;
}

// #13048: what makes a gesture «a scroll». A finger pulling DOWN on a sheet whose content stands at its top does not scroll anything, but iOS rubber-bands that scroller and
// fires `scroll` with a scrollTop at or below 0 — counting it made the swipe «a scroll», and the sheet needed a second try (or the handle). Only content that actually moved
// down from its top (scrollTop above 0) is a scroll. Pure, so it is tested without a DOM.
export function isContentScroll(scrollTop) {
    return typeof scrollTop === 'number' && scrollTop > 0;
}

export function attach(el, dotNet) {
    if (!el || !dotNet) return;
    detach(el);

    let x0 = 0, y0 = 0, armed = false, scrolled = false, fromHead = false;

    // A gesture that starts on a surface which owns its own drag (the crop stage pans a photo) is that
    // surface's, never a dismissal — panning the photo down must not close the editor.
    const OWN = '[data-no-swipe], [data-swipe-row], input, select, textarea, [role="switch"], [role="slider"]';
    const HEAD = '.fsh-grab, .fsh-head, [data-sheet-head]';

    // Every scrollable block from the touched element up to and including the sheet must stand at its top:
    // the sheet's own scrollTop alone is always 0 on a sheet whose body is an inner scroller.
    const atTop = target => {
        for (let n = target instanceof Element ? target : null; n; n = n.parentElement) {
            if (n.scrollHeight > n.clientHeight && n.scrollTop > 0) return false;
            if (n === el) break;
        }
        return true;
    };

    const start = (x, y, target) => {
        const t = target instanceof Element ? target : null;
        scrolled = false;
        x0 = x; y0 = y;
        if (t && t.closest(OWN) && !t.closest(HEAD)) { armed = false; return; }
        fromHead = !!(t && t.closest(HEAD));
        armed = fromHead || atTop(t);
    };
    const end = (x, y) => {
        if (!armed) return;
        armed = false;
        // A drag that STARTED on the handle is the handle's even when the sheet scrolled under the finger: an overflowing sheet is its own scroller, so a drag up on its handle scrolls it too (#7603).
        if (scrolled && !fromHead) return;
        const dx = x - x0, dy = y - y0;
        // Only the shared phone sheet (.fsh-sheet) has a full-screen state; it is a class set here, never by Blazor, so a re-render cannot drop it.
        const full = el.classList.contains('fsh-sheet');
        const raised = full && el.hasAttribute('data-full');
        const what = verdict(dx, dy, raised, el.scrollHeight > el.clientHeight, fromHead);
        if (what === 'raise' && full) { el.setAttribute('data-full', ''); el.scrollTop = 0; return; }
        if (what === 'lower') { el.removeAttribute('data-full'); return; }
        if (what !== 'close') return;
        // The circuit can be gone mid-gesture (navigated away, browser closed) — a rejected invoke is
        // not an error worth surfacing to the page.
        Promise.resolve(dotNet.invokeMethodAsync('SwipeClose')).catch(() => { });
    };

    const onTouchStart = e => { const t = e.touches[0]; if (t) start(t.clientX, t.clientY, e.target); };
    const onTouchEnd = e => { const t = e.changedTouches[0]; if (t) end(t.clientX, t.clientY); };
    const onTouchCancel = () => { armed = false; };
    // scroll does not bubble but is capturable: content that moved away from its top under the finger makes the gesture a scroll (an overscroll bounce does not, #13048).
    const onScroll = e => { if (isContentScroll(e.target && e.target.scrollTop)) scrolled = true; };
    // From 640px a sheet is a centred dialog with no swipe (component-canon §4d), so a mouse drag there is
    // a text selection, not a dismissal.
    const phone = () => window.matchMedia('(max-width: 599px)').matches;
    const onPointerDown = e => { if (e.pointerType === 'mouse' && phone()) start(e.clientX, e.clientY, e.target); };
    const onPointerUp = e => { if (e.pointerType === 'mouse' && phone()) end(e.clientX, e.clientY); };

    el.addEventListener('touchstart', onTouchStart, { passive: true });
    el.addEventListener('touchend', onTouchEnd, { passive: true });
    el.addEventListener('touchcancel', onTouchCancel, { passive: true });
    el.addEventListener('scroll', onScroll, { passive: true, capture: true });
    el.addEventListener('pointerdown', onPointerDown);
    el.addEventListener('pointerup', onPointerUp);

    bound.set(el, () => {
        el.removeEventListener('touchstart', onTouchStart);
        el.removeEventListener('touchend', onTouchEnd);
        el.removeEventListener('touchcancel', onTouchCancel);
        el.removeEventListener('scroll', onScroll, true);
        el.removeEventListener('pointerdown', onPointerDown);
        el.removeEventListener('pointerup', onPointerUp);
    });
}

// D52-N12 — the desktop «Меню» panel opens with the cursor in «Шукати в усьому» (the field wears its 2px take frame). The phone's sheet keeps focus on the dialog itself.
export function focusSearch(el) {
    if (!window.matchMedia('(min-width: 1024px)').matches) return;
    const input = el.querySelector('.dp .ms-in');
    if (input) input.focus();
}

export function detach(el) {
    const off = el && bound.get(el);
    if (off) {
        off();
        bound.delete(el);
    }
}
