// SPDX-License-Identifier: Apache-2.0
// D52-K6f (#9923) — the head of a list in a sheet or a panel is painted with the HOST's own face in the host's own coordinates: a sheet's face is a gradient over the sheet's height, so a head that
// painted the gradient's first colour showed a lighter rectangle (the sheet darkens down the head's height, the head did not). The gradient's size is the host's height, which only the browser knows;
// it is reported here, once and on every resize, as `--slf-host-h` on the head, and the head's CSS sizes its copy of the host's gradient with it. The head is pinned at the host's top, so the two
// gradients start at the same edge and agree at every point. Everything is local to the browser — nothing is reported to the circuit.
const bound = new WeakMap();

// The host is the nearest ancestor that scrolls: the box the sticky head pins inside.
function scroller(el) {
    for (let p = el.parentElement; p; p = p.parentElement) {
        const overflow = getComputedStyle(p).overflowY;
        if (overflow === 'auto' || overflow === 'scroll') return p;
    }
    return null;
}

export function detach(head) {
    if (!head) return;
    const observer = bound.get(head);
    if (observer) {
        observer.disconnect();
        bound.delete(head);
    }
    head.style.removeProperty('--slf-host-h');
}

export function attach(head) {
    if (!head) return;
    detach(head);

    const host = scroller(head);
    if (!host) return;

    const report = () => head.style.setProperty('--slf-host-h', `${host.clientHeight}px`);
    report();

    const observer = new ResizeObserver(report);
    observer.observe(host);
    bound.set(head, observer);
}
