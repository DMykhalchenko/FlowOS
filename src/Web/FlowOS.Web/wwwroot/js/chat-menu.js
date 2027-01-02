// SPDX-License-Identifier: Apache-2.0
// #14135 (boards ChatMore, ChatMessageMore, DeskChatMore, DeskChatMessageMore) — how a message is asked for its menu, and where a wide screen stands that menu. A message is asked by a long press (a finger),
// the right button (a mouse) or Enter on it. What the menu holds and what a row does is the component's (ChatSafety.razor); here are only the gesture, the width and the place.
const HOLD_MS = 500;
const MOVE_PX = 10;
const EDGE_PX = 8;
const watches = new Map();
const menus = new Map();

export function wide() {
    return !!window.matchMedia && window.matchMedia('(min-width: 1024px)').matches;
}

function reportable(target) {
    // A card inside a message is a link of its own: its long press stays the browser's.
    if (!target || !target.closest || target.closest('a')) return null;
    return target.closest('[data-message-menu]');
}

export function attach(token, root, dotnet) {
    const pane = root && root.closest && root.closest('.ic-pane');
    if (!pane) return;
    detach(token);
    let timer = 0;
    let from = null;
    let touched = null;
    let asked = 0;
    const cancel = () => { clearTimeout(timer); timer = 0; from = null; };
    const ask = (message, x, y) => {
        cancel();
        touched = null;
        asked = Date.now();
        const call = dotnet.invokeMethodAsync('OpenMessageMenu', message.dataset.messageMenu, wide(), Math.round(x), Math.round(y));
        if (call && call.catch) call.catch(() => detach(token));
    };
    const context = e => {
        // Android moves a long press to a link near the finger and cancels the touch: the message is the one the finger was put on.
        const message = touched ?? reportable(e.target);
        // Selected text keeps the browser's own menu: the person is copying.
        if (!message || String(window.getSelection?.() ?? '')) return;
        e.preventDefault();
        // Android raises this for the same long press the timer has just answered.
        if (Date.now() - asked < HOLD_MS) return;
        ask(message, e.clientX, e.clientY);
    };
    const down = e => {
        cancel();
        const message = e.pointerType === 'touch' ? reportable(e.target) : null;
        touched = message;
        if (!message) return;
        from = { x: e.clientX, y: e.clientY };
        timer = setTimeout(() => ask(message, from.x, from.y), HOLD_MS);
    };
    const move = e => {
        if (from && Math.hypot(e.clientX - from.x, e.clientY - from.y) > MOVE_PX) { cancel(); touched = null; }
    };
    const key = e => {
        if (e.key !== 'Enter' || !e.target.matches?.('[data-message-menu]')) return;
        e.preventDefault();
        const r = e.target.getBoundingClientRect();
        ask(e.target, r.left, r.bottom);
    };
    const on = [['contextmenu', context], ['pointerdown', down], ['pointermove', move], ['pointerup', cancel], ['pointercancel', cancel], ['keydown', key]];
    on.forEach(([type, fn]) => pane.addEventListener(type, fn));
    watches.set(token, { cancel, off: () => on.forEach(([type, fn]) => pane.removeEventListener(type, fn)) });
}

export function detach(token) {
    closeMenu(token);
    const w = watches.get(token);
    if (!w) return;
    w.cancel();
    w.off();
    watches.delete(token);
}

// Shown in the top layer, so no ancestor clips it. With no point it hangs under the «⋯» key, its right edge on the key's.
export function openMenu(token, panel, anchor, point, dotnet) {
    if (!panel) return;
    closeMenu(token);
    const opener = document.activeElement;
    try { panel.showPopover?.(); } catch { /* already open, or not allowed: the panel is a fixed box then */ }
    const r = anchor && anchor.getBoundingClientRect ? anchor.getBoundingClientRect() : { right: 0, bottom: 0 };
    const x = point ? point.x : r.right - panel.offsetWidth;
    const y = point ? point.y : r.bottom + EDGE_PX;
    panel.style.left = `${Math.max(EDGE_PX, Math.min(x, window.innerWidth - panel.offsetWidth - EDGE_PX))}px`;
    panel.style.top = `${Math.max(EDGE_PX, Math.min(y, window.innerHeight - panel.offsetHeight - EDGE_PX))}px`;
    const close = () => {
        const call = dotnet.invokeMethodAsync('CloseMenu');
        if (call && call.catch) call.catch(() => closeMenu(token));
    };
    const outside = e => { if (!panel.contains(e.target) && !(anchor && anchor.contains(e.target))) close(); };
    const keys = e => {
        const rows = [...panel.querySelectorAll('[role="menuitem"]')];
        const at = rows.indexOf(document.activeElement);
        if (e.key === 'ArrowDown') rows[(at + 1) % rows.length]?.focus();
        else if (e.key === 'ArrowUp') rows[(at - 1 + rows.length) % rows.length]?.focus();
        else if (e.key === 'Escape' || e.key === 'Tab') close();
        else return;
        e.preventDefault();
        e.stopPropagation();
    };
    document.addEventListener('pointerdown', outside, true);
    window.addEventListener('keydown', keys, true);
    window.addEventListener('resize', close);
    menus.set(token, { panel, opener, outside, keys, close });
    panel.querySelector('[role="menuitem"]')?.focus({ preventScroll: true });
}

export function closeMenu(token) {
    const m = menus.get(token);
    if (!m) return;
    menus.delete(token);
    document.removeEventListener('pointerdown', m.outside, true);
    window.removeEventListener('keydown', m.keys, true);
    window.removeEventListener('resize', m.close);
    try { m.panel.hidePopover?.(); } catch { /* already closed */ }
    // The focus goes back to what opened the menu, unless the person has already put it elsewhere.
    if (m.opener?.isConnected && (document.activeElement === document.body || m.panel.contains(document.activeElement)))
        m.opener.focus({ preventScroll: true });
}

// A step of the sheet replaced its words: the focus goes to the new title, so a screen reader says where the person is.
export function focusTitle(id) {
    requestAnimationFrame(() => document.getElementById(id)?.focus({ preventScroll: true }));
}
