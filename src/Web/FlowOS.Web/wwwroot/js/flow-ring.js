// SPDX-License-Identifier: Apache-2.0
// FlowRing gestures — component-canon §6a-gesture (#4770). Three triggers, ONE ratchet: the module
// decides LOCALLY whether a gesture is a ratchet and then calls .NET exactly once, with a direction.
// It never reports a position, a delta or a progress fraction, because the ring has no free
// positioning to report — it is a snap ratchet (§6a, «по одному»), and a Blazor Server circuit would
// pay a round-trip per pointermove for a value the component cannot use.
//
// Two rules here are load-bearing rather than tuning:
//   * ONE gesture moves ONE cell. Distance and velocity decide only WHETHER to fire. §6a-group's exit
//     cell sits at the wrap seam and is one ratchet away by construction; a distance-proportional
//     swipe would sail past it and make the exit silent again — the very thing that clause fixed.
//   * VERTICAL intent belongs to the feed. The ring is pinned across the top of a scrolling drum
//     (§6a-edge), so a band that swallowed vertical gestures would trap the page's scroll at the top.
//     Only a dominantly-horizontal drag, and only a horizontal wheel, ever ratchet.
const bound = new WeakMap();

const SWIPE = 36;   // px of horizontal travel before a drag is a ratchet rather than a tap
const WHEEL = 48;   // px of accumulated deltaX before a wheel burst is a ratchet
const SLIDE = 320;  // ms — the track's own slide; one ratchet per burst, matched to it

export function attach(el, dotNet) {
    if (!el || !dotNet) return;
    detach(el);

    let x0 = 0, y0 = 0, down = false, lock = false, acc = 0;

    // A ratchet is fired at most once per SLIDE. A trackpad emits a burst of wheel events per flick,
    // and without this one flick would cross the whole ring.
    const fire = dir => {
        lock = true;
        setTimeout(() => { lock = false; acc = 0; }, SLIDE);
        // The circuit can be gone mid-gesture (navigated away, browser closed) — a rejected invoke is
        // not an error worth surfacing to the page.
        Promise.resolve(dotNet.invokeMethodAsync('Ratchet', dir)).catch(() => { });
    };

    const onDown = e => { down = true; x0 = e.clientX; y0 = e.clientY; };
    const onCancel = () => { down = false; };

    const onUp = e => {
        if (!down) return;
        down = false;
        if (lock) return;
        const dx = e.clientX - x0, dy = e.clientY - y0;
        // A tap (dx below the threshold) must reach the peek button's own click handler untouched, and
        // a vertical drag is the feed's, not ours.
        if (Math.abs(dx) < SWIPE || Math.abs(dx) <= Math.abs(dy)) return;
        // Direction follows the TRACK: dragging left is the motion the track makes when the next cell
        // arrives from the right.
        fire(dx < 0 ? 1 : -1);
    };

    const onWheel = e => {
        // shift+wheel is how a mouse with no horizontal wheel expresses horizontal intent; a plain
        // vertical wheel is left entirely alone so it scrolls the feed under the band.
        const dx = e.deltaX || (e.shiftKey ? e.deltaY : 0);
        if (!dx) return;
        e.preventDefault();
        if (lock) return;
        acc += dx;
        if (Math.abs(acc) < WHEEL) return;
        const dir = acc > 0 ? 1 : -1;
        acc = 0;
        fire(dir);
    };

    el.addEventListener('pointerdown', onDown);
    el.addEventListener('pointerup', onUp);
    el.addEventListener('pointercancel', onCancel);
    // passive:false — the horizontal branch calls preventDefault so a trackpad flick does not also
    // trigger the browser's back-navigation overscroll.
    el.addEventListener('wheel', onWheel, { passive: false });

    bound.set(el, () => {
        el.removeEventListener('pointerdown', onDown);
        el.removeEventListener('pointerup', onUp);
        el.removeEventListener('pointercancel', onCancel);
        el.removeEventListener('wheel', onWheel);
    });
}

export function detach(el) {
    if (!el) return;
    const off = bound.get(el);
    if (!off) return;
    off();
    bound.delete(el);
}
