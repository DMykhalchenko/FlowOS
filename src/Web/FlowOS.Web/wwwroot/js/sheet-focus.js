// SPDX-License-Identifier: Apache-2.0
// Modal sheet focus management — D41-F3 / DEC-333 (#7613), component-canon §17. Everything here is LOCAL: the
// focus moves in the browser and nothing is reported to the circuit, the same economy as sheet-swipe.js.
//
//   open   → the control that opened the sheet is remembered BEFORE the focus moves, then the focus goes to the
//            sheet's title (the element aria-labelledby names), or to the dialog itself when it carries only an
//            aria-label;
//   Tab    → while the focus is inside the sheet it stays inside: from the last control Tab wraps to the first, from
//            the first (or from the title) Shift+Tab wraps to the last. The dialog's own keydown listener sees only
//            keys pressed while the focus is already inside, so it cannot catch a focus that arrives from outside;
//   focus  → a focus that arrives from OUTSIDE (a script, a screen reader's virtual cursor, the dock) is pulled back
//            to where it last was inside, by one document-level focusin guard on the TOPMOST sheet only. The page
//            behind is not made inert; this is a guard, not a wall;
//   beside → from 1024px a panel that stands beside its list (.fsh-sheet--beside-list, #13054) is not modal: the focus
//            moves in on open and is free to go back to the list;
//   close  → the focus returns to the control that opened the sheet, if that control is still on the page.
//
// A control that is no longer connected (the sheet was opened from a row the page has since replaced) is not
// refocused: the focus falls to the document, which is the honest answer rather than a jump to a stranger.
const bound = new WeakMap();
// The attached sheets, topmost last. Only the top one guards the focus: a sheet opened over a sheet must be able to
// take the focus away from the one below it.
const stack = [];

const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]):not([type="hidden"]), '
    + 'select:not([disabled]), textarea:not([disabled]), summary, [tabindex]:not([tabindex="-1"])';

// getClientRects() is empty for display:none; offsetParent is null for position:fixed, which a sheet's own
// children can legitimately be. visibility:hidden keeps the box but is not focusable, so it is checked on its own.
const shown = node => !node.hidden
    && node.getClientRects().length > 0
    && getComputedStyle(node).visibility !== 'hidden';

const beside = el => !!el.classList?.contains('fsh-sheet--beside-list') && window.matchMedia('(min-width: 1024px)').matches;

function onFocusIn(e) {
    const top = stack[stack.length - 1];
    if (!top || !top.el.isConnected) return;

    if (top.el.contains(e.target)) {
        top.last = e.target;
        return;
    }
    if (beside(top.el)) return;
    // The control that last held the focus may have been re-rendered away; the title is always there.
    const back = top.last.isConnected && top.el.contains(top.last) ? top.last : top.target;
    back.focus({ preventScroll: true });
}

function pop(record) {
    const at = stack.indexOf(record);
    if (at >= 0) stack.splice(at, 1);
    if (stack.length === 0) document.removeEventListener('focusin', onFocusIn);
}

function unbind(el) {
    const record = bound.get(el);
    if (record) {
        el.removeEventListener('keydown', record.onKeyDown);
        pop(record);
        bound.delete(el);
    }
    return record;
}

export function attach(el, titleId) {
    if (!el) return;
    unbind(el);

    const opener = document.activeElement;
    if (beside(el)) el.setAttribute('aria-modal', 'false');

    const named = titleId ? document.getElementById(titleId) : null;
    const target = named && el.contains(named) ? named : el;
    if (target !== el && !target.hasAttribute('tabindex'))
        target.setAttribute('tabindex', '-1');

    const onKeyDown = e => {
        if (e.key !== 'Tab' || beside(el)) return;

        const stops = Array.from(el.querySelectorAll(FOCUSABLE)).filter(shown);
        if (stops.length === 0) {
            e.preventDefault();
            target.focus({ preventScroll: true });
            return;
        }

        const first = stops[0], last = stops[stops.length - 1], at = document.activeElement;
        if (e.shiftKey && (at === first || at === target || at === el)) {
            e.preventDefault();
            last.focus({ preventScroll: true });
        } else if (!e.shiftKey && at === last) {
            e.preventDefault();
            first.focus({ preventScroll: true });
        }
    };

    const record = { el, target, opener, onKeyDown, last: target };
    el.addEventListener('keydown', onKeyDown);
    if (stack.length === 0) document.addEventListener('focusin', onFocusIn);
    stack.push(record);
    bound.set(el, record);

    target.focus({ preventScroll: true });
}

export function detach(el) {
    const record = el && unbind(el);
    const opener = record && record.opener;
    if (opener && opener !== document.body && opener.isConnected)
        opener.focus({ preventScroll: true });
}
