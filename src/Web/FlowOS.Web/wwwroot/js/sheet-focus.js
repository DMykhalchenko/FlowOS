// SPDX-License-Identifier: Apache-2.0
// Modal sheet focus management — D41-F3 / DEC-333 (#7613), component-canon §17. Everything here is LOCAL: the
// focus moves in the browser and nothing is reported to the circuit, the same economy as sheet-swipe.js.
//
//   open   → the control that opened the sheet is remembered BEFORE the focus moves, then the focus goes to the
//            sheet's title (the element aria-labelledby names), or to the dialog itself when it carries only an
//            aria-label;
//   Tab    → stays inside the sheet: from the last control it wraps to the first, from the first (or from the
//            title) Shift+Tab wraps to the last;
//   close  → the focus returns to the control that opened the sheet, if that control is still on the page.
//
// A control that is no longer connected (the sheet was opened from a row the page has since replaced) is not
// refocused: the focus falls to the document, which is the honest answer rather than a jump to a stranger.
const bound = new WeakMap();

const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]):not([type="hidden"]), '
    + 'select:not([disabled]), textarea:not([disabled]), summary, [tabindex]:not([tabindex="-1"])';

// getClientRects() is empty for display:none; offsetParent is null for position:fixed, which a sheet's own
// children can legitimately be.
const shown = node => !node.hidden && node.getClientRects().length > 0;

function unbind(el) {
    const record = bound.get(el);
    if (record) {
        el.removeEventListener('keydown', record.onKeyDown);
        bound.delete(el);
    }
    return record;
}

export function attach(el, titleId) {
    if (!el) return;
    unbind(el);

    const opener = document.activeElement;

    const named = titleId ? document.getElementById(titleId) : null;
    const target = named && el.contains(named) ? named : el;
    if (target !== el && !target.hasAttribute('tabindex'))
        target.setAttribute('tabindex', '-1');
    target.focus({ preventScroll: true });

    const onKeyDown = e => {
        if (e.key !== 'Tab') return;

        const stops = Array.from(el.querySelectorAll(FOCUSABLE)).filter(shown);
        if (stops.length === 0) {
            e.preventDefault();
            target.focus({ preventScroll: true });
            return;
        }

        const first = stops[0], last = stops[stops.length - 1], at = document.activeElement;
        if (!el.contains(at)) {
            e.preventDefault();
            first.focus({ preventScroll: true });
        } else if (e.shiftKey && (at === first || at === target || at === el)) {
            e.preventDefault();
            last.focus({ preventScroll: true });
        } else if (!e.shiftKey && at === last) {
            e.preventDefault();
            first.focus({ preventScroll: true });
        }
    };

    el.addEventListener('keydown', onKeyDown);
    bound.set(el, { onKeyDown, opener });
}

export function detach(el) {
    const record = el && unbind(el);
    const opener = record && record.opener;
    if (opener && opener !== document.body && opener.isConnected)
        opener.focus({ preventScroll: true });
}
