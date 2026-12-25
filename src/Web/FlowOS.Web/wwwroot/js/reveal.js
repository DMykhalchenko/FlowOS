// SPDX-License-Identifier: Apache-2.0
// #13490 — brings a message to the middle of the view, clear of the dock at the foot of the screen.
export function reveal(element) {
    if (!element)
        return;

    const calm = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    element.scrollIntoView({ block: 'center', behavior: calm ? 'auto' : 'smooth' });
}
