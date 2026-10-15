// SPDX-License-Identifier: Apache-2.0
// #7658 / D47-L1..L3 — the measurements and the three browser defaults OptionPicker's desktop popover cannot get
// from C#. Nothing here decides WHAT is chosen: the cursor, the filter and the pick live in the component, where
// they are testable; this module only (1) answers phone-or-desktop, (2) cancels the browser's default for the keys
// the component handles, (3) places the panel and flips it above when it does not fit, (4) tells the component
// about a press outside, and (5) keeps the cursor row in view.
const guards = new WeakMap();
const placements = new WeakMap();
const outsides = new WeakMap();

// The same 640px line the sheet's own swipe/backdrop rules use (component-canon §4d).
export function isDesktop() {
    return window.matchMedia?.('(min-width: 640px)').matches === true;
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

// A fixed panel, not an absolute one: a picker sits inside sheets and scrolling panels, and an absolute child of one
// would be clipped by it or widen its scroll area. Under the trigger; above it when the room below is too short and
// the room above is longer. Re-run on resize and on any scroll, so it never drifts from its field.
export function place(panel, trigger) {
    if (!panel || !trigger) return;
    const apply = () => {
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
    unplace(panel);
    apply();
    window.addEventListener('resize', apply);
    window.addEventListener('scroll', apply, true);
    placements.set(panel, apply);
}

export function unplace(panel) {
    const apply = placements.get(panel);
    if (!apply) return;
    window.removeEventListener('resize', apply);
    window.removeEventListener('scroll', apply, true);
    placements.delete(panel);
}

// A press anywhere outside `root` closes the popover. pointerdown, not click: the press that opened it has ended.
export function watchOutside(root, dotnet) {
    if (!root) return;
    unwatchOutside(root);
    const handler = e => {
        if (!root.contains(e.target)) dotnet.invokeMethodAsync('CloseFromOutside');
    };
    document.addEventListener('pointerdown', handler, true);
    outsides.set(root, handler);
}

export function unwatchOutside(root) {
    const handler = outsides.get(root);
    if (!handler) return;
    document.removeEventListener('pointerdown', handler, true);
    outsides.delete(root);
}

// The cursor moves with the keyboard, not the pointer: it is scrolled into the list's window and nothing else
// (block: 'nearest' never scrolls the page).
export function reveal(id) {
    document.getElementById(id)?.scrollIntoView({ block: 'nearest' });
}
