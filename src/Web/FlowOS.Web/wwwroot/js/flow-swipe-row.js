// SPDX-License-Identifier: Apache-2.0
// Swipe keys of a row — boards Swipe*, SwipeMap, D15-W1…W7 (#8762). Wholly local: the drag moves the row with a transform and never calls .NET; the keys are ordinary Blazor
// buttons, so pressing one is the only round-trip. Touch on a phone only (< 768, no hover) — the page's own horizontal gestures (the day strip, the feed ring) keep working
// because a drag becomes a swipe only after HORIZONTAL_START px on this row and only when it is dominantly horizontal (W7).
const bound = new WeakMap();

const HORIZONTAL_START = 10; // px of dominantly-horizontal travel before the row follows the finger
const OPEN_AT = 0.4;         // fraction of the keys' width the row must be dragged past to stay open

let openRow = null;          // D15-W3: one row open at a time
let rows = 0;                // attached rows — the one document listener lives while any is attached

// A tap anywhere outside the open row's keys closes it (W3); a tap on the open row's own face closes it without opening the class under it. ONE listener for all rows: a
// listener per row would test each tap against the OTHER rows' keys and swallow a press on the open row's own key.
function outside(e) {
    if (!openRow) return;
    const keys = openRow.querySelector(':scope > .fsr-keys');
    if (keys && keys.contains(e.target)) return;
    const onOwnFace = openRow.contains(e.target);
    close(openRow);
    if (onOwnFace) { e.preventDefault(); e.stopPropagation(); }
}

const phone = () => window.matchMedia('(max-width: 767.98px) and (hover: none)').matches;

function close(root) {
    const face = root.querySelector(':scope > .fsr-face');
    if (face) face.style.transform = '';
    root.removeAttribute('data-open');
    root.removeAttribute('data-dragging');
    if (openRow === root) openRow = null;
}

export function attach(root) {
    if (!root) return;
    detach(root);

    const face = root.querySelector(':scope > .fsr-face');
    const keys = root.querySelector(':scope > .fsr-keys');
    if (!face || !keys) return;

    let x0 = 0, y0 = 0, base = 0, tracking = false, engaged = false, width = 0;

    const start = e => {
        if (!phone()) return;
        const t = e.touches[0];
        x0 = t.clientX; y0 = t.clientY; tracking = true; engaged = false;
        width = keys.getBoundingClientRect().width || keys.scrollWidth;
        base = root.hasAttribute('data-open') ? -width : 0;
    };

    const move = e => {
        if (!tracking) return;
        const t = e.touches[0];
        const dx = t.clientX - x0, dy = t.clientY - y0;
        if (!engaged) {
            if (Math.abs(dx) < HORIZONTAL_START || Math.abs(dx) <= Math.abs(dy)) {
                if (Math.abs(dy) > HORIZONTAL_START) tracking = false; // vertical intent belongs to the feed
                return;
            }
            engaged = true;
            if (openRow && openRow !== root) close(openRow);
            root.setAttribute('data-dragging', '');
        }
        const x = Math.min(0, Math.max(-width, base + dx)); // left only, never past the keys
        face.style.transform = `translateX(${x}px)`;
        e.preventDefault();
    };

    const end = e => {
        if (!tracking) return;
        tracking = false;
        if (!engaged) return;
        root.removeAttribute('data-dragging');
        const t = e.changedTouches[0];
        const x = Math.min(0, Math.max(-width, base + (t.clientX - x0)));
        if (Math.abs(x) > width * OPEN_AT) {
            face.style.transform = `translateX(${-width}px)`;
            root.setAttribute('data-open', '');
            openRow = root;
        } else {
            close(root);
        }
    };

    // Pressing a key closes the row; the button's own click still reaches .NET.
    const keyClick = () => close(root);

    // D39-R2: «Дії» opens the row without the gesture and hands the focus to the first key; Escape closes it and gives the focus back.
    const more = root.querySelector(':scope > [data-fsr-more]');
    const moreClick = () => {
        if (openRow && openRow !== root) close(openRow);
        width = keys.getBoundingClientRect().width || keys.scrollWidth;
        face.style.transform = `translateX(${-width}px)`;
        root.setAttribute('data-open', '');
        openRow = root;
        keys.querySelector('button')?.focus();
    };
    const escape = e => {
        if (e.key !== 'Escape' || !root.hasAttribute('data-open')) return;
        e.stopPropagation();
        close(root);
        more?.focus();
    };

    root.addEventListener('touchstart', start, { passive: true });
    root.addEventListener('touchmove', move, { passive: false });
    root.addEventListener('touchend', end);
    root.addEventListener('touchcancel', end);
    keys.addEventListener('click', keyClick);
    more?.addEventListener('click', moreClick);
    root.addEventListener('keydown', escape);
    if (++rows === 1) document.addEventListener('click', outside, true);

    bound.set(root, () => {
        root.removeEventListener('touchstart', start);
        root.removeEventListener('touchmove', move);
        root.removeEventListener('touchend', end);
        root.removeEventListener('touchcancel', end);
        keys.removeEventListener('click', keyClick);
        more?.removeEventListener('click', moreClick);
        root.removeEventListener('keydown', escape);
        if (--rows === 0) document.removeEventListener('click', outside, true);
        if (openRow === root) openRow = null;
    });
}

export function detach(root) {
    const off = bound.get(root);
    if (off) { off(); bound.delete(root); }
}
