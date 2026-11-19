// SPDX-License-Identifier: Apache-2.0
// #7658 / D47-L1..L3 — the measurements and the three browser defaults OptionPicker's desktop popover cannot get
// from C#. Nothing here decides WHAT is chosen: the cursor, the filter and the pick live in the component, where
// they are testable; this module only (1) answers phone-or-desktop, (2) cancels the browser's default for the keys
// the component handles, (3) places the panel and flips it above when it does not fit, (4) tells the component
// about a press outside, and (5) keeps the cursor row in view.
const guards = new WeakMap();

// The same 640px line the sheet's own swipe/backdrop rules use (component-canon §4d).
export function isDesktop() {
    return window.matchMedia?.('(min-width: 600px)').matches === true;
}

// D52-D1: a window never opens a window from 1024px up — the wizard's choice list (#10933) is a popover there and the
// phone sheet below it, so it asks this line rather than the 600px one above.
export function isWide() {
    return window.matchMedia?.('(min-width: 1024px)').matches === true;
}

// A Blazor handler cannot cancel a default per key (the decision would arrive after the browser had acted), so the
// keys are named here: an arrow must not scroll the page, Home/End must not move the caret, Enter must not submit
// the form the picker sits in, Escape must not clear a type=search field. Blazor still receives every event.
export function guardKeys(el, keys) {
    if (!el) return;
    const previous = guards.get(el);
    if (previous) el.removeEventListener('keydown', previous);
    const handler = e => { if (keys.includes(e.key)) e.preventDefault(); };
    el.addEventListener('keydown', handler);
    guards.set(el, handler);
}

// The panel and its anchor are gone from the page by the time the component is torn down, and a Blazor ElementReference to
// a removed element is no use to the browser — so the caller names its open popover with a TOKEN it keeps (panel-focus.js's
// rule), never with an element. A listener that is still on `document` or `window` after its element left the page cleans
// itself up on its next call, so a missed teardown costs one event, not a leak that keeps calling a disposed .NET object.
const placements = new Map();
const outsides = new Map();

// The panel is shown in the TOP LAYER (the Popover API, `popover="manual"` on the element), not merely `position: fixed`.
// A fixed box takes the page as its containing block only when no ancestor has a transform, filter or contain — and a
// picker sits inside sheets that END their entrance animation on `transform: translateY(0)` and clip with `overflow`:
// measured in an open sheet, a fixed child at (100, 100) drew at (541, 350.5) and was clipped by it, while the same child
// in the top layer drew at (100, 100). `manual` means the browser does no light-dismiss of its own: the outside press
// and Escape are ours. Where the API is absent the panel is still a fixed box, as before.
//
// Under the trigger; above it when the room below is too short and the room above is longer. Re-run on resize and on any
// scroll, so it never drifts from its field.
export function place(token, panel, trigger) {
    if (!panel || !trigger) return;
    unplace(token);
    try { panel.showPopover?.(); } catch { /* already open, or not allowed: the panel is a fixed box then */ }
    const apply = () => {
        if (!panel.isConnected) { unplace(token); return; }
        const r = trigger.getBoundingClientRect();
        const gap = 4, margin = 8;
        const height = panel.offsetHeight;
        const below = window.innerHeight - r.bottom - margin;
        const above = r.top - margin;
        const flip = height > below && above > below;
        panel.style.left = `${Math.round(r.left)}px`;
        panel.style.width = `${Math.round(r.width)}px`;
        if (flip) {
            panel.style.top = 'auto';
            panel.style.bottom = `${Math.round(window.innerHeight - r.top + gap)}px`;
        } else {
            panel.style.bottom = 'auto';
            panel.style.top = `${Math.round(r.bottom + gap)}px`;
        }
        panel.dataset.placement = flip ? 'above' : 'below';
    };
    apply();
    window.addEventListener('resize', apply);
    window.addEventListener('scroll', apply, true);
    placements.set(token, apply);
}

export function unplace(token) {
    const apply = placements.get(token);
    if (!apply) return;
    window.removeEventListener('resize', apply);
    window.removeEventListener('scroll', apply, true);
    placements.delete(token);
}

// A press anywhere outside `root` closes the popover. pointerdown, not click: the press that opened it has ended.
export function watchOutside(token, root, dotnet, ignore) {
    if (!root) return;
    unwatchOutside(token);
    const handler = e => {
        if (!root.isConnected) { unwatchOutside(token); return; }
        if (root.contains(e.target) || ignore?.contains?.(e.target)) return;
        // A component disposed under us rejects the call: that is the end of this watch.
        dotnet.invokeMethodAsync('CloseFromOutside')?.catch?.(() => unwatchOutside(token));
    };
    document.addEventListener('pointerdown', handler, true);
    outsides.set(token, handler);
}

export function unwatchOutside(token) {
    const handler = outsides.get(token);
    if (!handler) return;
    document.removeEventListener('pointerdown', handler, true);
    outsides.delete(token);
}

// The cursor moves with the keyboard, not the pointer: it is scrolled into the list's window and nothing else
// (block: 'nearest' never scrolls the page).
export function reveal(id) {
    document.getElementById(id)?.scrollIntoView({ block: 'nearest' });
}
