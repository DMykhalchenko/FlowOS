// SPDX-License-Identifier: Apache-2.0
// TS-001 §6 — the only measurement OptionPicker performs. It toggles a data attribute that CSS
// reads (.opt-inline[data-overflow="true"] ~ .opt-more) to reveal the "Усі ▾" expander; it never
// switches which CONTROL renders (that would visibly change the field's identity mid-session,
// which is exactly the "tap target resizes with its value" class of defect this component exists
// to remove). One-directional: DOM measurement → dataset attribute, no .NET callback needed.
const observers = new WeakMap();

export function observe(el) {
    if (!el || observers.has(el)) return;
    const ro = new ResizeObserver(entries => {
        for (const { target } of entries)
            target.dataset.overflow = String(target.scrollHeight > target.clientHeight + 1);
    });
    ro.observe(el);
    observers.set(el, ro);
}

export function unobserve(el) {
    const ro = observers.get(el);
    if (!ro) return;
    ro.disconnect();
    observers.delete(el);
}
