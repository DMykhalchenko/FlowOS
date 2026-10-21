// SPDX-License-Identifier: Apache-2.0
// FlowCalendar month swipe — docs/ui/components/FlowCalendar/spec.md → Header controls. A horizontal
// swipe on the month GRID pages the month, the same step as the ‹ › arrows. The module decides locally
// whether a gesture is a page turn and calls .NET once with the direction (+1 next, -1 previous); it
// never reports a position, so a swipe costs one circuit round-trip, like a tap on an arrow.
//
// Attached to the shell, which outlives the grid (the grid unmounts on a mode switch or a reload), so a
// gesture counts only when it STARTED on the grid and the shell is in Month mode. A gesture that starts
// in the day panel or on the Week list is theirs. Touch only: a mouse has the arrows.
//
// While the phone day-panel sheet is up the grid above it is also the sheet's outside (component-canon §4d,
// #6963): a dominantly-downward drag of CLOSE px that starts on the grid closes the sheet, a sideways one
// still pages. Direction alone decides, so a swipe-down can never be taken for a page turn.
const bound = new WeakMap();

const PAGE = 50;   // px of horizontal travel before a drag is a page turn rather than a tap
const SLOPE = 1.5; // horizontal must dominate vertical by this factor, so a scroll never turns the month
const CLOSE = 60;  // px of downward travel that closes the open phone sheet (same as sheet-swipe.js)
const RAISE = 40;  // px of upward travel on an overflowing sheet that raises it to the header (#7280)

export function attach(el, dotNet) {
    if (!el || !dotNet) return;
    detach(el);

    let x0 = 0, y0 = 0, armed = false;

    // The panel is a bottom sheet only below 768px, and only a user-opened one (not the default today-focus).
    const sheetUp = () => el.classList.contains('fcal-shell--has-panel')
        && !el.classList.contains('fcal-shell--panel-default')
        && window.matchMedia('(max-width: 767px)').matches;

    const onTouchStart = e => {
        const t = e.touches[0];
        armed = e.touches.length === 1
            && !!t
            && el.classList.contains('fcal-shell--month')
            && !!e.target.closest?.('.fcal-grid');
        if (armed) { x0 = t.clientX; y0 = t.clientY; }
    };
    const onTouchEnd = e => {
        if (!armed) return;
        armed = false;
        const t = e.changedTouches[0];
        if (!t) return;
        const dx = t.clientX - x0, dy = t.clientY - y0;
        if (sheetUp() && dy >= CLOSE && dy > Math.abs(dx)) {
            Promise.resolve(dotNet.invokeMethodAsync('SwipeClose')).catch(() => { });
            return;
        }
        if (Math.abs(dx) < PAGE || Math.abs(dx) < Math.abs(dy) * SLOPE) return;
        // The circuit can be gone mid-gesture — a rejected invoke is not an error worth surfacing.
        Promise.resolve(dotNet.invokeMethodAsync('SwipePage', dx < 0 ? 1 : -1)).catch(() => { });
    };
    const onTouchCancel = () => { armed = false; raiseArmed = false; };

    // #7280 — a sheet whose day does not fit is raised to the header by an upward swipe that starts on it; it is
    // the only position in which it scrolls. `data-overflow` is set below, by this module, never by Blazor.
    let py0 = 0, px0 = 0, raiseArmed = false;
    const onRaiseStart = e => {
        const t = e.touches[0];
        const panel = t && e.target.closest?.('.fcal-panel');
        raiseArmed = e.touches.length === 1 && !!panel
            && panel.hasAttribute('data-overflow')
            && !panel.classList.contains('fcal-panel--raised')
            && window.matchMedia('(max-width: 767px)').matches;
        if (raiseArmed) { px0 = t.clientX; py0 = t.clientY; }
    };
    const onRaiseEnd = e => {
        if (!raiseArmed) return;
        raiseArmed = false;
        const t = e.changedTouches[0];
        if (!t) return;
        const dy = t.clientY - py0, dx = t.clientX - px0;
        if (-dy < RAISE || Math.abs(dy) <= Math.abs(dx)) return;
        Promise.resolve(dotNet.invokeMethodAsync('SwipeRaise')).catch(() => { });
    };

    // Whether the open sheet's content outgrows its resting height. Measured at rest only: the raised sheet has
    // room by construction, and flipping the flag there would make the grip stop saying it can be lowered.
    const measure = () => {
        const panel = el.querySelector('.fcal-panel');
        if (!panel || panel.classList.contains('fcal-panel--raised')) return;
        panel.toggleAttribute('data-overflow', panel.scrollHeight - panel.clientHeight > 1);
    };
    const ro = new ResizeObserver(measure);
    const watchPanel = () => {
        ro.disconnect();
        const panel = el.querySelector('.fcal-panel');
        if (panel) {
            ro.observe(panel);
            const body = panel.querySelector('.fcal-panel-body');
            if (body) ro.observe(body);
        }
        measure();
    };
    const mo = new MutationObserver(watchPanel);
    mo.observe(el, { childList: true, subtree: true });
    watchPanel();

    el.addEventListener('touchstart', onTouchStart, { passive: true });
    el.addEventListener('touchstart', onRaiseStart, { passive: true });
    el.addEventListener('touchend', onTouchEnd, { passive: true });
    el.addEventListener('touchend', onRaiseEnd, { passive: true });
    el.addEventListener('touchcancel', onTouchCancel, { passive: true });

    bound.set(el, () => {
        ro.disconnect();
        mo.disconnect();
        el.removeEventListener('touchstart', onTouchStart);
        el.removeEventListener('touchstart', onRaiseStart);
        el.removeEventListener('touchend', onTouchEnd);
        el.removeEventListener('touchend', onRaiseEnd);
        el.removeEventListener('touchcancel', onTouchCancel);
    });
}

export function detach(el) {
    const off = el && bound.get(el);
    if (off) {
        off();
        bound.delete(el);
    }
}

// #8201 C4 — the week grid of DeskCalWeek. A block's place is data (hours from the grid's first line, a share of the column), written to the element through the CSSOM — the
// one way a style reaches a page whose CSP forbids the style attribute. 58px is the hour (the stylesheet's own constant).
const HOUR = 58;

export function placeGrid(root) {
    if (!root) return;
    const num = (el, name) => Number.parseFloat(el.dataset[name]);
    for (const body of root.querySelectorAll('.fcal-wgrid-body[data-hours]'))
        body.style.height = `${HOUR * num(body, 'hours')}px`;
    for (const el of root.querySelectorAll('.fcal-wgrid [data-top]')) {
        el.style.top = `${HOUR * num(el, 'top')}px`;
        if (el.dataset.height !== undefined) el.style.height = `${HOUR * num(el, 'height')}px`;
        if (el.dataset.left !== undefined) el.style.left = `${num(el, 'left')}%`;
        if (el.dataset.width !== undefined) el.style.width = `${num(el, 'width')}%`;
    }
    // The hours scroll in their own container; it opens at the current hour once per week shown, so a re-render does not throw the reader back.
    for (const scroller of root.querySelectorAll('.fcal-wgrid-scroll[data-week]')) {
        if (scroller.dataset.opened === scroller.dataset.week) continue;
        scroller.dataset.opened = scroller.dataset.week;
        scroller.scrollTop = HOUR * num(scroller, 'openAt');
    }
}
