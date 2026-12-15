// SPDX-License-Identifier: Apache-2.0
// D52-X99 — the strip of days over the schedule is a jump, not a filter: bring the header of the day to the top of the view and put the focus on it.
export function jump(id) {
    const el = document.getElementById(id);
    if (!el) {
        return false;
    }

    const calm = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    el.scrollIntoView({ behavior: calm ? 'auto' : 'smooth', block: 'start' });
    el.focus({ preventScroll: true });
    return true;
}
