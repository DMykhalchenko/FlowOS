// SPDX-License-Identifier: Apache-2.0
// #7603 (DEC-330, D39-G1) — a swipe left or right over the strip of days or the halls of «Зали» moves to the neighbouring day,
// the same step as a tap on the day. The module decides locally whether a drag is a page turn and calls .NET once with the
// direction (+1 next, -1 previous); .NET picks the day, so it also knows the first and the last. Same rule and numbers as the
// strip of days of the schedule sheet (studio-sheets.js, DAY_SWIPE): a dominantly horizontal drag of DAY_SWIPE px, so a vertical
// scroll is never taken for it (D15-W7). Touch only: a mouse has the day keys.
const bound = new WeakMap();

const DAY_SWIPE = 60;
const SLOPE = 1.5;

export function direction(dx, dy) {
    if (Math.abs(dx) < DAY_SWIPE || Math.abs(dx) <= Math.abs(dy) * SLOPE) return 0;
    return dx < 0 ? 1 : -1;
}

export function attach(el, dotNet) {
    if (!el || !dotNet) return;
    detach(el);

    let x0 = 0, y0 = 0, armed = false;

    const onTouchStart = e => {
        const t = e.touches[0];
        armed = e.touches.length === 1 && !!t
            && !!e.target.closest?.('.sh-days, .sh-hall')
            && !e.target.closest?.('[data-no-swipe], input, select, textarea');
        if (armed) { x0 = t.clientX; y0 = t.clientY; }
    };
    const onTouchEnd = e => {
        if (!armed) return;
        armed = false;
        const t = e.changedTouches[0];
        if (!t) return;
        const dir = direction(t.clientX - x0, t.clientY - y0);
        if (dir === 0) return;
        // The circuit can be gone mid-gesture — a rejected invoke is not an error worth surfacing.
        Promise.resolve(dotNet.invokeMethodAsync('SwipeDay', dir)).catch(() => { });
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
    if (off) { off(); bound.delete(el); }
}
