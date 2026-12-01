// SPDX-License-Identifier: Apache-2.0
// Master-detail panel focus — D41-F4 / DEC-333 (#7613), component-canon §17. The desktop panel is NOT modal, so unlike
// sheet-focus.js there is no Tab trap and no guard: the list stays reachable. What this module does is the two ends of
// the panel's life, locally in the browser:
//
//   open  → the control that opened the panel (the row) is remembered BEFORE the focus moves, then the focus goes to
//           the panel's title — the first heading inside it, or the panel itself when it has none;
//   close → the focus returns to that row, if it is still on the page; if the action took the row out of the list
//           (D41-F6a: «Скасувати» on the last row), to the NEXT row, else the PREVIOUS one, else the heading of the list
//           (a single screen: the page h1). The neighbours are remembered when the panel opens, because once the row is
//           gone there is nobody left to ask.
//
// It is called on the closed → open transition only. Choosing ANOTHER row while the panel is open updates the panel
// without moving the focus, which is what lets ↑ ↓ over the rows drive it, so the page never calls open() twice.
//
// The panel element is gone from the page once the panel closes, and a Blazor ElementReference to a removed element is
// no use to the browser — so the caller names its open panel with a token it keeps, not with the element.
const openers = new Map();

const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]):not([type="hidden"]), '
    + 'select:not([disabled]), textarea:not([disabled]), summary, [tabindex]:not([tabindex="-1"])';

const focusableIn = node => node && (node.matches(FOCUSABLE) ? node : node.querySelector(FOCUSABLE));

// The row the opener belongs to is the opener itself or the nearest ancestor that has a sibling: a button inside a row
// wrapper has none of its own.
function rowOf(opener) {
    const master = opener.closest('.fmd-master');
    let row = opener;
    while (row !== master && !row.nextElementSibling && !row.previousElementSibling && row.parentElement)
        row = row.parentElement;
    return row;
}

export function open(token, panel) {
    if (!panel) return;
    const opener = document.activeElement;
    const record = { opener, next: null, previous: null, master: null };
    if (opener && opener !== document.body) {
        const row = rowOf(opener);
        record.next = row.nextElementSibling;
        record.previous = row.previousElementSibling;
        record.master = opener.closest('.fmd-master');
    }
    openers.set(token, record);

    focusTitleOf(panel);
}

function focusTitleOf(panel) {
    const title = panel.querySelector('h1, h2, h3, [data-fmd-title]') || panel;
    if (!title.hasAttribute('tabindex'))
        title.setAttribute('tabindex', '-1');
    title.focus({ preventScroll: true });
}

// #11240 — a dismissal that only steps BACK inside the open panel (the pay choice → the class, D52 DeskPay) takes the focused control out of the page with the step, so the focus falls to the body and the panel's own Esc never hears
// the next key. Called after such a dismissal rendered: when the focus is no longer inside the panel it goes to the panel's title, as on open. A focus that is still inside (a step that kept its control) is left alone.
export function keepInside(panel) {
    if (!panel || panel.contains(document.activeElement)) return;
    focusTitleOf(panel);
}

export function close(token) {
    const record = openers.get(token);
    openers.delete(token);
    if (!record) return;

    const { opener, next, previous, master } = record;
    if (opener && opener !== document.body && opener.isConnected) {
        opener.focus({ preventScroll: true });
        return;
    }

    for (const neighbour of [next, previous]) {
        const target = neighbour && neighbour.isConnected ? focusableIn(neighbour) : null;
        if (target) {
            target.focus({ preventScroll: true });
            return;
        }
    }

    const heading = (master && master.isConnected && master.querySelector('h1, h2, h3, [data-fmd-title]'))
        || document.querySelector('h1');
    if (heading) {
        if (!heading.hasAttribute('tabindex'))
            heading.setAttribute('tabindex', '-1');
        heading.focus({ preventScroll: true });
    }
}
