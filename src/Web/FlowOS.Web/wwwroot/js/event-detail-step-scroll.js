// SPDX-License-Identifier: Apache-2.0
// #6132 — a booked-but-unpaid class's pay-timing step (and every other .ev-step: cancel, pay,
// add-participant, reschedule, conduct) renders in the body AFTER the hero photo/rows/price/
// description/capacity — canon-required (component-canon §6b: no step in EventDetail is a sheet).
// On a class with enough of that content (a cover photo + a description was enough, measured live
// on staging), the step opens below the fold and nothing brings it into view — the student has to
// find it by scrolling, twice: once for the step, once again for the pay step it can lead to.
//
// Positioning is INSTANT, same rule as feed-focus.js's centreNow: opening a step is not a motion the
// user asked to watch, so `prefers-reduced-motion` is satisfied unconditionally by never animating.
export function bringIntoView(step) {
    if (!step) return;

    const scroller = findScroller(step);
    if (!scroller) return;

    const stepTop = step.offsetTop - scroller.offsetTop;
    const stepBottom = stepTop + step.offsetHeight;
    const viewTop = scroller.scrollTop;
    const viewBottom = viewTop + scroller.clientHeight;

    // Already fully visible — do nothing rather than nudge a step the student can already see.
    if (stepTop >= viewTop && stepBottom <= viewBottom) return;

    // Prefer showing the step's own top (its own hint/first option) over its bottom when it is
    // taller than the scrollport — matches the "hunt for the option" complaint, not the "hunt for
    // the last row" one.
    const top = stepBottom - viewTop > scroller.clientHeight
        ? stepTop
        : stepBottom - scroller.clientHeight;

    scroller.scrollTo({ top: Math.max(0, top), behavior: 'auto' });
}

// .ev-step lives inside FlowMasterDetail's .fmd-detail pane, which owns the scroll on both narrow
// (bottom sheet) and wide (side pane) — see FlowMasterDetail.razor.css. Walked rather than hardcoded
// so this keeps working if EventDetail is ever hosted somewhere else with a different scroller.
function findScroller(el) {
    for (let n = el.parentElement; n && n !== document.body; n = n.parentElement) {
        const oy = getComputedStyle(n).overflowY;
        if (oy === 'auto' || oy === 'scroll') return n;
    }
    return null;
}

// #6655 — the pay step's dock key presses the body's own pay control (LiqPay submit button / monobank
// link), so the checkout the dock starts is the checkout the body shows, not a second one.
export function activate(el) {
    // #10376 — a ref that never reached the page arrives as a plain object, not an element: refusing it here
    // leaves the caller to report «не доступно» instead of throwing inside the circuit.
    if (el instanceof HTMLElement) el.click();
}
