// SPDX-License-Identifier: Apache-2.0
// #9483 — the menu a key of ActionRow opens over itself («Ще», boards StudentCardMore / DeskStudentCardMore). The menu is shown in the
// TOP LAYER (the Popover API, popover="manual"), not as a fixed box: FlowDock has a backdrop-filter, and a fixed child of such an element
// is anchored to the dock, not the page (component-canon §4d). There is NO page scrim — the board draws none; the menu closes on a press
// outside it, on Escape, and on a second press of its own key (that one is the key's own click, so the outside watch ignores the key).
// Nothing here decides WHAT a row does: the rows and the pick live in the component.
const watches = new Map();

function anchorOf(root) {
    return root.querySelector('.ar-key[aria-expanded="true"] .ar-circle');
}

export function open(token, panel, root, dotnet) {
    if (!panel || !root) return;
    close(token);
    try { panel.showPopover?.(); } catch { /* already open, or not allowed: the panel is a fixed box then */ }
    const gap = 8;
    const place = () => {
        const anchor = anchorOf(root);
        if (!panel.isConnected || !anchor) return;
        const r = anchor.getBoundingClientRect();
        // The right edge of the menu stands 8 px past the right edge of the key's circle; the menu stands 8 px above the circle.
        // Never past the left edge of the page: with few keys the circle stands near it, and the menu then starts at the margin instead.
        const margin = 8;
        const right = Math.min(window.innerWidth - margin, r.right + gap);
        const left = Math.max(margin, right - panel.offsetWidth);
        panel.style.left = `${Math.round(left)}px`;
        panel.style.right = 'auto';
        panel.style.top = 'auto';
        panel.style.bottom = `${Math.round(window.innerHeight - r.top + gap)}px`;
    };
    place();
    const outside = e => {
        if (!panel.isConnected) { close(token); return; }
        if (panel.contains(e.target) || e.target.closest?.('.ar-key[aria-expanded="true"]')) return;
        dotnet.invokeMethodAsync('CloseMenuFromOutside')?.catch?.(() => close(token));
    };
    const escape = e => {
        if (e.key !== 'Escape') return;
        // The panel or page behind owns Escape too (a detail closes on it): while the menu is open the key is the menu's alone.
        e.preventDefault();
        e.stopImmediatePropagation();
        dotnet.invokeMethodAsync('CloseMenuFromOutside')?.catch?.(() => close(token));
    };
    document.addEventListener('pointerdown', outside, true);
    window.addEventListener('keydown', escape, true);
    window.addEventListener('resize', place);
    window.addEventListener('scroll', place, true);
    watches.set(token, { panel, outside, escape, place });
    panel.querySelector('[role="menuitem"]')?.focus({ preventScroll: true });
}

export function close(token) {
    const w = watches.get(token);
    if (!w) return;
    document.removeEventListener('pointerdown', w.outside, true);
    window.removeEventListener('keydown', w.escape, true);
    window.removeEventListener('resize', w.place);
    window.removeEventListener('scroll', w.place, true);
    try { w.panel.hidePopover?.(); } catch { /* already closed */ }
    watches.delete(token);
}
