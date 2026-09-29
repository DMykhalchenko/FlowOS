// SPDX-License-Identifier: Apache-2.0
// FlowCalendar month swipe — docs/ui/components/FlowCalendar/spec.md → Header controls. A horizontal
// swipe on the month GRID pages the month, the same step as the ‹ › arrows. The module decides locally
// whether a gesture is a page turn and calls .NET once with the direction (+1 next, -1 previous); it
// never reports a position, so a swipe costs one circuit round-trip, like a tap on an arrow.
//
// Attached to the shell, which outlives the grid (the grid unmounts on a mode switch or a reload), so a
// gesture counts only when it STARTED on the grid and the shell is in Month mode. A gesture that starts
// in the day panel or on the Week list is theirs. Touch only: a mouse has the arrows.
const bound = new WeakMap();

const PAGE = 50;   // px of horizontal travel before a drag is a page turn rather than a tap
const SLOPE = 1.5; // horizontal must dominate vertical by this factor, so a scroll never turns the month

export function attach(el, dotNet) {
    if (!el || !dotNet) return;
    detach(el);

    let x0 = 0, y0 = 0, armed = false;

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
        if (Math.abs(dx) < PAGE || Math.abs(dx) < Math.abs(dy) * SLOPE) return;
        // The circuit can be gone mid-gesture — a rejected invoke is not an error worth surfacing.
        Promise.resolve(dotNet.invokeMethodAsync('SwipePage', dx < 0 ? 1 : -1)).catch(() => { });
    };
    const onTouchCancel = () => { armed = false; };

    el.addEventListener('touchstart', onTouchStart, { passive: true });
    el.addEventListener('touchend', onTouchEnd, { passive: true });
    el.addEventListener('touchcancel', onTouchCancel, { passive: true });

    bound.set(el, () => {
        el.removeEventListener('touchstart', onTouchStart);
        el.removeEventListener('touchend', onTouchEnd);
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
