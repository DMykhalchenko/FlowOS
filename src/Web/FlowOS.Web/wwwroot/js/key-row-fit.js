// SPDX-License-Identifier: Apache-2.0
// #6835, component-canon §3b — the one measurement a key row performs. A container query cannot do
// this: it compares a width with a literal, not with `keyCount × 44px`, and it cannot derive the equal
// group size (see components/FlowKeyRow/spec.md). Same shape as opt-overflow.js: DOM measurement →
// attributes, no .NET callback. The only things written are `data-captions`, `data-state`, `order`,
// `data-key-folded` / `data-line-start` and the toggle's own label/hidden — CSS does the rest.
const FULL_KEY_PX = 64;
const ICON_KEY_PX = 44;
const rows = new WeakMap();

function reset(row, keys) {
    row.querySelectorAll(':scope > .fkr-br').forEach(b => b.remove());
    for (const k of keys) {
        k.style.order = '';
        k.removeAttribute('data-key-folded');
        k.removeAttribute('data-line-start');
    }
}

function setToggle(toggle, shown, expanded, hiddenCount) {
    if (!toggle) return;
    toggle.hidden = !shown;
    if (!shown) return;
    toggle.setAttribute('aria-expanded', String(expanded));
    const label = expanded ? toggle.dataset.labelLess : toggle.dataset.labelMore.replace('{0}', String(hiddenCount));
    toggle.setAttribute('aria-label', label);
}

function layout(row) {
    const toggle = row.querySelector(':scope > [data-key-toggle]');
    const keys = [...row.querySelectorAll(':scope > [data-key]')].filter(k => k !== toggle);
    reset(row, keys);
    const cs = getComputedStyle(row);
    const width = row.clientWidth - parseFloat(cs.paddingLeft) - parseFloat(cs.paddingRight);
    if (width === 0 || keys.length === 0) return;

    if (keys.length * FULL_KEY_PX <= width) {
        row.dataset.captions = 'on';
        row.dataset.state = 'full';
        setToggle(toggle, false);
        return;
    }
    row.dataset.captions = 'off';
    if (keys.length * ICON_KEY_PX <= width) {
        row.dataset.state = 'icons';
        setToggle(toggle, false);
        return;
    }

    row.dataset.state = 'grouped';
    const expanded = row.dataset.expanded === 'true';
    const pinned = keys.filter(k => k.hasAttribute('data-key-pinned'));
    const hideable = keys.filter(k => !k.hasAttribute('data-key-pinned'));
    const perLine = Math.floor(width / ICON_KEY_PX);
    const firstLine = Math.max(1, perLine - pinned.length - 1);
    const lines = Math.ceil(hideable.length / firstLine);
    const group = Math.ceil(hideable.length / lines);

    // DOM order is [pinned-before…] [hideable…] [toggle] [pinned-after…]; `order` re-seats it per line.
    let order = 0;
    const seat = (el, lineStart) => {
        el.style.order = String(order++);
        if (lineStart) el.setAttribute('data-line-start', '');
    };
    const brk = () => {
        const b = document.createElement('i');
        b.className = 'fkr-br';
        b.setAttribute('aria-hidden', 'true');
        b.style.order = String(order++);
        row.appendChild(b);
    };

    const firstIdx = keys.findIndex(k => !k.hasAttribute('data-key-pinned'));
    keys.forEach((k, i) => {
        if (!k.hasAttribute('data-key-pinned')) return;
        // pinned keys keep their side of the run; they sit on the first line in every state.
        k.dataset.pinnedSide = i < firstIdx ? 'before' : 'after';
    });
    const before = pinned.filter(k => k.dataset.pinnedSide === 'before');
    const after = pinned.filter(k => k.dataset.pinnedSide === 'after');

    before.forEach((k, i) => seat(k, i === 0));
    hideable.slice(0, group).forEach((k, i) => seat(k, before.length === 0 && i === 0));
    const folded = hideable.slice(group);
    if (!expanded && toggle) seat(toggle, false);
    after.forEach(k => seat(k, false));

    if (expanded) {
        for (let i = 0; i < folded.length; i += group) {
            brk();
            folded.slice(i, i + group).forEach((k, j) => seat(k, j === 0));
        }
        if (toggle) seat(toggle, false);
    } else {
        folded.forEach(k => k.setAttribute('data-key-folded', ''));
    }
    setToggle(toggle, true, expanded, folded.length);
}

export function observe(anchor) {
    const row = anchor?.closest('[data-key-row]');
    if (!row || rows.has(row)) return;
    const ro = new ResizeObserver(() => layout(row));
    ro.observe(row);
    const onClick = e => {
        if (!e.target.closest('[data-key-toggle]')) return;
        row.dataset.expanded = String(row.dataset.expanded !== 'true');
        layout(row);
    };
    row.addEventListener('click', onClick);
    rows.set(row, { ro, onClick });
    layout(row);
}

export function unobserve(anchor) {
    const row = anchor?.closest?.('[data-key-row]');
    const entry = row && rows.get(row);
    if (!entry) return;
    entry.ro.disconnect();
    row.removeEventListener('click', entry.onClick);
    rows.delete(row);
}
