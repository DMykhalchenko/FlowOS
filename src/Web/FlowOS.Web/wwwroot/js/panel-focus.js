// SPDX-License-Identifier: Apache-2.0
// Master-detail panel focus — D41-F4 / DEC-333 (#7613), component-canon §17. The desktop panel is NOT modal, so unlike
// sheet-focus.js there is no Tab trap and no guard: the list stays reachable. What this module does is the two ends of
// the panel's life, locally in the browser:
//
//   open  → the control that opened the panel (the row) is remembered BEFORE the focus moves, then the focus goes to
//           the panel's title — the first heading inside it, or the panel itself when it has none;
//   close → the focus returns to that row, if it is still on the page.
//
// It is called on the closed → open transition only. Choosing ANOTHER row while the panel is open updates the panel
// without moving the focus, which is what lets ↑ ↓ over the rows drive it, so the page never calls open() twice.
//
// The panel element is gone from the page once the panel closes, and a Blazor ElementReference to a removed element is
// no use to the browser — so the caller names its open panel with a token it keeps, not with the element.
const openers = new Map();

export function open(token, panel) {
    if (!panel) return;
    openers.set(token, document.activeElement);

    const title = panel.querySelector('h1, h2, h3, [data-fmd-title]') || panel;
    if (!title.hasAttribute('tabindex'))
        title.setAttribute('tabindex', '-1');
    title.focus({ preventScroll: true });
}

export function close(token) {
    const opener = openers.get(token);
    openers.delete(token);
    if (opener && opener !== document.body && opener.isConnected)
        opener.focus({ preventScroll: true });
}
