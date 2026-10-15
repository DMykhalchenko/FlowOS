// SPDX-License-Identifier: Apache-2.0
// The focus of a confirmation step — D41-F6a / DEC-333, component-canon §18. Everything here is LOCAL to the browser.
//
//   enter  → the focus goes to the first control of the REQUIRED STEP; with none, to «Назад». It never goes to the
//            destructive key, so Enter on entry confirms nothing. Esc is heard on the document in the capture phase:
//            the dock is outside the sheet, and the sheet's own Escape (which closes the whole sheet) must not run;
//   leave  → left by «Назад» or Esc, the focus returns to the key of the previous dock that OPENED the step
//            (data-dock-role="confirm-opener"). Left by success, nothing here moves the focus: the sheet's own close
//            places it on the row (panel-focus.js).
const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]):not([type="hidden"]), '
    + 'select:not([disabled]), textarea:not([disabled]), summary, [tabindex]:not([tabindex="-1"])';

const shown = node => !node.hidden
    && node.getClientRects().length > 0
    && getComputedStyle(node).visibility !== 'hidden';

const bound = new WeakMap();

// The dock is drawn by another component in the same or the next render, so the target may not exist yet: ask again on
// each frame, for about a third of a second, and then stop rather than wait for ever.
function focusWhenThere(find, tries = 20) {
    const target = find();
    if (target) {
        target.focus({ preventScroll: true });
        return;
    }
    if (tries > 0)
        requestAnimationFrame(() => focusWhenThere(find, tries - 1));
}

function dockKey(role) {
    const key = document.querySelector(`[data-dock-role="${role}"]`);
    return key && !key.disabled ? key : null;
}

export function enter(root, dotNet, hasRequiredStep) {
    if (!root) return;
    leaveQuietly(root);

    const onKeyDown = e => {
        if (e.key !== 'Escape') return;
        e.preventDefault();
        e.stopPropagation();
        dotNet.invokeMethodAsync('EscapePressed');
    };
    document.addEventListener('keydown', onKeyDown, true);
    bound.set(root, onKeyDown);

    if (hasRequiredStep) {
        focusWhenThere(() => {
            const slot = root.querySelector('[data-confirm-required]');
            const first = slot && Array.from(slot.querySelectorAll(FOCUSABLE)).find(shown);
            return first || dockKey('back');
        });
    } else {
        focusWhenThere(() => dockKey('back'));
    }
}

function leaveQuietly(root) {
    const onKeyDown = bound.get(root);
    if (onKeyDown) document.removeEventListener('keydown', onKeyDown, true);
    bound.delete(root);
}

export function leave(root, returnToOpener) {
    if (root) leaveQuietly(root);
    if (!returnToOpener) return;
    focusWhenThere(() => dockKey('confirm-opener'));
}
