// SPDX-License-Identifier: Apache-2.0
// FlowCalendar month and week swipe — docs/ui/components/FlowCalendar/spec.md → Header controls. A horizontal
// swipe on the month GRID pages the month, the same step as the ‹ › arrows. The module decides locally
// whether a gesture is a page turn and calls .NET once with the direction (+1 next, -1 previous); it
// never reports a position, so a swipe costs one circuit round-trip, like a tap on an arrow.
//
// Attached to the shell, which outlives the grid (the grid unmounts on a mode switch or a reload), so a
// gesture counts only when it STARTED on the grid and the shell is in Month mode. A gesture that starts
// in the day panel or on the Week list is theirs. Touch only: a mouse has the arrows.
//
// While the phone day-panel sheet is up the grid above it is also the sheet's outside (component-canon §4d,
// #6963): a dominantly-downward drag of CLOSE px that starts on the grid closes the sheet, a sideways one
// still pages. Direction alone decides, so a swipe-down can never be taken for a page turn.
const bound = new WeakMap();

const PAGE = 50;   // px of horizontal travel before a drag is a page turn rather than a tap
const SLOPE = 1.5; // horizontal must dominate vertical by this factor, so a scroll never turns the month
const CLOSE = 60;  // px of downward travel that closes the open phone sheet (same as sheet-swipe.js)
const RAISE = 40;  // px of upward travel on an overflowing sheet that raises it to the header (#7280)

export function attach(el, dotNet) {
    if (!el || !dotNet) return;
    detach(el);

    let x0 = 0, y0 = 0, armed = false;

    // The panel is a bottom sheet only below 768px, and only a user-opened one (not the default today-focus).
    const sheetUp = () => el.classList.contains('fcal-shell--has-panel')
        && !el.classList.contains('fcal-shell--panel-default')
        && window.matchMedia('(max-width: 767px)').matches;

    const onTouchStart = e => {
        const t = e.touches[0];
        // #7603 (D39-G1) — the Week mode pages the same way: a swipe that starts on the strip of days or the list of the
        // week turns the WEEK, as the arrows do. A row that swipes for its own keys keeps its drag (D15-W7).
        const onMonth = el.classList.contains('fcal-shell--month') && !!e.target.closest?.('.fcal-grid');
        const onWeek = el.classList.contains('fcal-shell--week') && !!e.target.closest?.('.fcal-wstrip, .fcal-week')
            && !e.target.closest?.('[data-fsr]');
        armed = e.touches.length === 1 && !!t && (onMonth || onWeek);
        if (armed) { x0 = t.clientX; y0 = t.clientY; }
    };
    const onTouchEnd = e => {
        if (!armed) return;
        armed = false;
        const t = e.changedTouches[0];
        if (!t) return;
        const dx = t.clientX - x0, dy = t.clientY - y0;
        if (sheetUp() && dy >= CLOSE && dy > Math.abs(dx)) {
            Promise.resolve(dotNet.invokeMethodAsync('SwipeClose')).catch(() => { });
            return;
        }
        if (Math.abs(dx) < PAGE || Math.abs(dx) < Math.abs(dy) * SLOPE) return;
        // The circuit can be gone mid-gesture — a rejected invoke is not an error worth surfacing.
        Promise.resolve(dotNet.invokeMethodAsync('SwipePage', dx < 0 ? 1 : -1)).catch(() => { });
    };
    const onTouchCancel = () => { armed = false; raiseArmed = false; };

    // #7280 — a sheet whose day does not fit is raised to the header by an upward swipe that starts on it; it is
    // the only position in which it scrolls. `data-overflow` is set below, by this module, never by Blazor.
    let py0 = 0, px0 = 0, raiseArmed = false;
    const onRaiseStart = e => {
        const t = e.touches[0];
        const panel = t && e.target.closest?.('.fcal-panel');
        raiseArmed = e.touches.length === 1 && !!panel
            && panel.hasAttribute('data-overflow')
            && !panel.classList.contains('fcal-panel--raised')
            && window.matchMedia('(max-width: 767px)').matches;
        if (raiseArmed) { px0 = t.clientX; py0 = t.clientY; }
    };
    const onRaiseEnd = e => {
        if (!raiseArmed) return;
        raiseArmed = false;
        const t = e.changedTouches[0];
        if (!t) return;
        const dy = t.clientY - py0, dx = t.clientX - px0;
        if (-dy < RAISE || Math.abs(dy) <= Math.abs(dx)) return;
        Promise.resolve(dotNet.invokeMethodAsync('SwipeRaise')).catch(() => { });
    };

    // Whether the open sheet's content outgrows its resting height. Measured at rest only: the raised sheet has
    // room by construction, and flipping the flag there would make the grip stop saying it can be lowered.
    const measure = () => {
        const panel = el.querySelector('.fcal-panel');
        if (!panel || panel.classList.contains('fcal-panel--raised')) return;
        panel.toggleAttribute('data-overflow', panel.scrollHeight - panel.clientHeight > 1);
    };
    const ro = new ResizeObserver(measure);
    const watchPanel = () => {
        ro.disconnect();
        const panel = el.querySelector('.fcal-panel');
        if (panel) {
            ro.observe(panel);
            const body = panel.querySelector('.fcal-panel-body');
            if (body) ro.observe(body);
        }
        measure();
    };
    const mo = new MutationObserver(watchPanel);
    mo.observe(el, { childList: true, subtree: true });
    watchPanel();

    el.addEventListener('touchstart', onTouchStart, { passive: true });
    el.addEventListener('touchstart', onRaiseStart, { passive: true });
    el.addEventListener('touchend', onTouchEnd, { passive: true });
    el.addEventListener('touchend', onRaiseEnd, { passive: true });
    el.addEventListener('touchcancel', onTouchCancel, { passive: true });

    // #8201 C2f — whether the window is below 768 px, the breakpoint the stylesheet draws the old phone screen at; told once now and again on every crossing (a rotation).
    const phone = window.matchMedia('(max-width: 767.98px)');
    const reportWidth = () => Promise.resolve(dotNet.invokeMethodAsync('PhoneWidth', phone.matches)).catch(() => { });
    phone.addEventListener('change', reportWidth);
    reportWidth();

    bound.set(el, () => {
        ro.disconnect();
        mo.disconnect();
        el.removeEventListener('touchstart', onTouchStart);
        el.removeEventListener('touchstart', onRaiseStart);
        el.removeEventListener('touchend', onTouchEnd);
        el.removeEventListener('touchend', onRaiseEnd);
        el.removeEventListener('touchcancel', onTouchCancel);
        phone.removeEventListener('change', reportWidth);
    });
}

export function detach(el) {
    const off = el && bound.get(el);
    if (off) {
        off();
        bound.delete(el);
    }
}

// #8201 C4 — the week grid of DeskCalWeek. A block's place is data (hours from the grid's first line, a share of the column), written to the element through the CSSOM — the
// one way a style reaches a page whose CSP forbids the style attribute. The grid draws the whole day and scrolls; the hour's height is what makes the VISIBLE hours
// (board DeskCalWeekHours, data-vis-start / data-vis-end on the scroller) exactly fill the frame, never less than MIN_HOUR.
const MIN_HOUR = 42;
const DAY = 24;

const num = (el, name) => Number.parseFloat(el.dataset[name]);

export function placeGrid(root, dotNet) {
    if (!root) return;
    for (const scroller of root.querySelectorAll('.fcal-wgrid-scroll[data-week]')) layoutWeek(scroller, dotNet);
}

function layoutWeek(scroller, dotNet) {
    const body = scroller.querySelector('.fcal-wgrid-body');
    if (!body) return;
    const from = num(scroller, 'visStart');
    const to = num(scroller, 'visEnd');
    const hour = Math.max(MIN_HOUR, scroller.clientHeight / Math.max(1, to - from));
    const key = `${scroller.dataset.week}|${from}|${to}`;
    const previous = num(body, 'hourPx');
    const keepHour = scroller.dataset.opened === key && previous > 0 ? scroller.scrollTop / previous : null;

    body.dataset.hourPx = String(hour);
    body.style.height = `${hour * DAY}px`;
    for (const el of body.querySelectorAll('[data-top]')) {
        el.style.top = `${hour * num(el, 'top')}px`;
        if (el.dataset.height !== undefined) el.style.height = `${hour * num(el, 'height')}px`;
        if (el.dataset.left !== undefined) el.style.left = `${num(el, 'left')}%`;
        if (el.dataset.width !== undefined) el.style.width = `${num(el, 'width')}%`;
    }
    for (const col of body.querySelectorAll('.fcal-wcol')) col.style.backgroundSize = `100% ${hour}px`;
    wireCreate(body, dotNet);

    // The scroll opens on the first visible hour once per week and interval shown, so a re-render does not throw the reader back; a resize keeps the hour at the top.
    if (keepHour !== null) {
        scroller.scrollTop = keepHour * hour;
    } else {
        scroller.dataset.opened = key;
        scroller.scrollTop = hour * from;
    }

    if (!scroller.dataset.observed && typeof ResizeObserver !== 'undefined') {
        scroller.dataset.observed = '1';
        let queued = false;
        new ResizeObserver(() => {
            if (queued) return;
            queued = true;
            requestAnimationFrame(() => { queued = false; if (scroller.isConnected) layoutWeek(scroller, dotNet); });
        }).observe(scroller);
    }
}

// A creator's click on an empty hour of the week: the hovered hour shows «+ 11:00 · нове заняття» (the board's ghost) and a click reports the day and the hour. The ghost is one
// element the page draws; the module only places it and writes its label through a data attribute (the stylesheet prints it), so Blazor's own DOM is never edited.
function wireCreate(body, dotNet) {
    if (body.dataset.wired === '1' || body.dataset.create !== '1' || !dotNet) return;
    body.dataset.wired = '1';
    const ghost = body.querySelector('.fcal-wghost');
    if (!ghost) return;
    let target = null;

    const hide = () => { ghost.style.display = 'none'; target = null; };
    hide();

    body.addEventListener('pointermove', e => {
        if (e.pointerType === 'touch') return;
        const col = e.target.closest('.fcal-wcol');
        if (!col || e.target.closest('.fcal-wev')) { hide(); return; }
        const hour = num(body, 'hourPx');
        const rect = col.getBoundingClientRect();
        const offset = Math.floor((e.clientY - rect.top) / hour);
        const hours = Number.parseInt(body.dataset.hours, 10);
        if (offset < Number.parseFloat(col.dataset.from) || offset < 0 || offset >= hours) { hide(); return; }
        const time = `${String(offset).padStart(2, '0')}:00`;
        target = { date: col.dataset.date, time };
        ghost.dataset.label = `+ ${time} · ${body.dataset.new}`;
        ghost.style.left = `${col.offsetLeft + 4}px`;
        ghost.style.width = `${col.offsetWidth - 8}px`;
        ghost.style.top = `${hour * offset + 2}px`;
        ghost.style.height = `${Math.max(24, hour - 4)}px`;
        ghost.style.display = 'flex';
    });
    body.addEventListener('pointerleave', hide);
    body.addEventListener('click', e => {
        if (!target || e.target.closest('.fcal-wev')) return;
        dotNet.invokeMethodAsync('CreateAt', target.date, target.time);
    });
}

// C6e: a tap on the week strip brings that day's classes up. Scrolling is not navigation — a `#fragment` NavigateTo resolves against the app's base address and leaves the calendar — so the list
// scrolls itself. Smooth, unless the person asks for less motion.
export function scrollToDay(root, id) {
    const el = root?.querySelector(`#${CSS.escape(id)}`);
    if (!el) return;
    const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
    el.scrollIntoView({ block: 'start', behavior: calm ? 'auto' : 'smooth' });
}

// #7321 — the phone week is the list scrolled to today (D13-A9): once per loaded week, to today's group, or to the next day that has classes when today has none.
// The group ids sort as dates. A desktop week is the hour grid and its list is hidden, so nothing moves there; a week wholly in the past stays at its top.
export function scrollWeekToToday(root, todayId) {
    const days = [...(root?.querySelectorAll('.fcal-week-day') ?? [])].filter(d => d.offsetParent !== null);
    const el = days.find(d => d.id >= todayId);
    if (!el) return;
    el.scrollIntoView({ block: 'start', behavior: 'auto' });
    // The pinned header sits over the top of the scroller: bring the group's own header out from under it.
    const pinned = [...root.querySelectorAll('.fcal-header, .fcal-pin')].filter(e => getComputedStyle(e).position === 'sticky');
    const under = Math.max(0, ...pinned.map(e => e.getBoundingClientRect().bottom));
    const gap = el.getBoundingClientRect().top - under;
    if (gap >= 0) return;
    let scroller = el.parentElement;
    while (scroller && !/(auto|scroll)/.test(getComputedStyle(scroller).overflowY)) scroller = scroller.parentElement;
    (scroller ?? document.scrollingElement).scrollBy({ top: gap, behavior: 'auto' });
}
