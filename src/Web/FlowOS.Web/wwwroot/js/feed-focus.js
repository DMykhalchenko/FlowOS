// SPDX-License-Identifier: Apache-2.0
// TRC-FEED-PROJECTION-001 / #2283 — land the feed drum's scroll on «зараз».
//
// The Стрічка is a scroll-driven perspective drum (component-canon §6a): rows curl over the top and
// bottom rollers away from the focus at the scrollport CENTRE. Opening top-anchored leaves nothing
// above the focus to curl up, so the barrel reads flat at rest. This module scrolls the drum's
// scroller so the row the server marked `data-fd-now` (the item nearest now) sits at that centre.
//
// Geometry is read from LAYOUT (offsetTop/offsetHeight), never getBoundingClientRect: the drum's
// rows carry rotateX + scale from the scroll-timeline, so their client rects are the projected,
// foreshortened boxes — scrolling by those would land short and then shift again as the transforms
// re-evaluate at the new scroll offset.
//
// Positioning is always INSTANT. The centred focus is the drum's rest state, not a motion: a smooth
// scroll would animate content the user never asked to move and sweep across every row on the way. `prefers-reduced-motion` is therefore satisfied unconditionally.

export function centreNow(drum) {
    // An unrendered @ref reaches here as a plain object, not an element — some feed views have no drum.
    if (!(drum instanceof Element)) return;

    const target = drum.querySelector('[data-fd-now]');
    if (!target) return;

    const scroller = findScroller(drum);
    if (!scroller) return;

    const top = layoutTop(target) - layoutTop(scroller)
        + target.offsetHeight / 2
        - scroller.clientHeight / 2;

    scroller.scrollTo({ top: Math.max(0, top), behavior: 'auto' });
}

export function scrollToTop() {
    // The feed's rows scroll inside its own scroller (the list-page mechanism, #9462); a page without one scrolls in the content area.
    (document.querySelector('.me-feed .flow-list-scroll') ?? document.querySelector('main.flow-content'))?.scrollTo({ top: 0, behavior: 'auto' });
}

// The drum scrolls inside main.flow-content, not the document (app.css: the page itself never
// scrolls). Walk up to whichever ancestor actually owns the overflow — FlowMasterDetail nesting
// means the drum's depth below it is not fixed.
function findScroller(el) {
    for (let n = el.parentElement; n && n !== document.body; n = n.parentElement) {
        const oy = getComputedStyle(n).overflowY;
        if (oy === 'auto' || oy === 'scroll') return n;
    }
    return document.querySelector('main.flow-content');
}

// Untransformed document-relative top, summed up the offsetParent chain. Taking the difference of
// two such sums cancels whatever common ancestor the chains share, so the scroller itself need not
// be positioned. offsetTop is measured to the offsetParent's PADDING edge, so each hop must also add
// that parent's top border (clientTop) — without it a bordered positioned wrapper anywhere between
// the scroller and the row would silently shift the landing by its border width.
function layoutTop(el) {
    let y = 0;
    for (let n = el; n; n = n.offsetParent) {
        y += n.offsetTop;
        if (n.offsetParent) y += n.offsetParent.clientTop;
    }
    return y;
}
