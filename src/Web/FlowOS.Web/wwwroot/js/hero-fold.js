// SPDX-License-Identifier: Apache-2.0
// Owner 19.11, boards SpacePublicLong / SpacePublicShort — the section keys of a public space on a phone are one column. On a short screen
// the column keeps as many keys as fit and ends with «Ще», which opens the rest above it. The boards: 390×844 draws all six keys,
// a low screen (D52-X75a, SpacePublicShortLow) lets the column rise to the top bar. On a tall screen its top also stays a fifth of the
// screen below the top edge, so the photo stays visible above it; the fifth is a reading of the boards, not a number written on them.
//
// The arithmetic is a pure function so `dotnet test` runs this very file; the DOM half is the thin shape of the other delegated scripts.
// A column marked `data-fold="more"` is measured; without this script every key is drawn.
(function (root) {
    var CLEAR_TOP = 0.2;
    // D52-X75a (board SpacePublicShortLow): on a screen up to this high the column may rise to the top bar, so the keys matter more than the photo above them.
    var LOW_SCREEN = 700;

    // How high the column may rise: 12 px under the top bar, and on a tall screen no higher than a fifth of it.
    function ceiling(barBottom, screen) { return Math.max(barBottom + 12, screen > LOW_SCREEN ? screen * CLEAR_TOP : 0); }

    // foot: where the column ends (px from the top of the hero); barBottom: where the top bar ends; screen: the hero's height; the keys are
    // keyH tall, gap apart. -> { show, folded }: how many keys stay in the column, and whether the rest hide behind «Ще».
    function fit(foot, barBottom, screen, keyH, gap, total) {
        if (!(keyH > 0) || total < 1) return { show: total, folded: false };
        var room = foot - ceiling(barBottom, screen);
        var all = total * keyH + (total - 1) * gap;
        if (all <= room) return { show: total, folded: false };
        // n keys and «Ще» = n + 1 round buttons and n gaps.
        var n = Math.floor((room + gap) / (keyH + gap)) - 1;
        if (n < 1) n = 1;
        if (n >= total) return { show: total, folded: false };
        return { show: n, folded: true };
    }

    function px(value) { var v = parseFloat(value); return isFinite(v) ? v : 0; }

    function measure(nav) {
        var keys = Array.prototype.slice.call(nav.querySelectorAll('.pub-hero-section:not(.pub-hero-more)'));
        var more = nav.querySelector('.pub-hero-more');
        keys.forEach(function (k) { k.removeAttribute('data-fold-hidden'); });
        nav.removeAttribute('data-folded');
        if (more) more.hidden = true;
        if (keys.length < 2 || !more) return;

        var screen = nav.closest('.pub-hero-screen');
        var bar = screen && screen.querySelector('.pub-hero-bar');
        var next = nav.nextElementSibling;
        if (!screen || !bar || !next) return;

        var cs = getComputedStyle(nav);
        var gap = px(cs.rowGap);
        var keyH = keys[0].getBoundingClientRect().height;
        // The column's foot is fixed by what sits under it (the photo dots or the name); its top is where the keys end up.
        var top = screen.getBoundingClientRect().top;
        var foot = next.getBoundingClientRect().top - px(cs.marginBottom) - top;
        var barBottom = bar.getBoundingClientRect().bottom - top;
        var height = screen.getBoundingClientRect().height;
        var result = fit(foot, barBottom, height, keyH, gap, keys.length);
        nav.style.removeProperty('--fold-room');
        if (!result.folded) return;

        keys.forEach(function (k, i) { if (i >= result.show) k.setAttribute('data-fold-hidden', ''); });
        nav.setAttribute('data-folded', '');
        more.hidden = false;
        // Opened, the column is still never taller than the room above its foot: past that it scrolls, so it cannot cover the top bar.
        nav.style.setProperty('--fold-room', Math.max(foot - ceiling(barBottom, height), 0) + 'px');
    }

    var api = { fit: fit };
    root.flowosHeroFold = api;

    if (typeof document === 'undefined') return;

    var queued = false;
    function measureAll() {
        queued = false;
        document.querySelectorAll('.pub-hero-sections[data-fold="more"]').forEach(measure);
    }
    // A page that is not painted yet (an in-app browser loading behind its host app, a background tab) never runs animation frames, and a
    // frame that never comes would leave every key drawn and the column running up under the top bar: a timer asks as well, whichever
    // comes first measures, and the other finds nothing queued.
    function schedule() {
        if (queued) return;
        queued = true;
        var run = function () { if (queued) measureAll(); };
        if (root.requestAnimationFrame) root.requestAnimationFrame(run);
        root.setTimeout(run, 100);
    }

    document.addEventListener('click', function (e) {
        var more = e.target && e.target.closest && e.target.closest('.pub-hero-more');
        if (!more) return;
        var nav = more.closest('.pub-hero-sections');
        if (!nav) return;
        var open = !nav.hasAttribute('data-open');
        if (open) nav.setAttribute('data-open', ''); else nav.removeAttribute('data-open');
        more.setAttribute('aria-expanded', open ? 'true' : 'false');
        // The column is anchored at its foot, where «Ще» is: a column that scrolls starts there, not at the first key.
        if (open) nav.scrollTop = nav.scrollHeight;
    });

    root.addEventListener('resize', schedule);
    root.addEventListener('orientationchange', schedule);
    root.addEventListener('load', schedule);
    if (root.visualViewport) root.visualViewport.addEventListener('resize', schedule);
    if (document.fonts && document.fonts.ready) document.fonts.ready.then(schedule);
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', schedule); else schedule();

    // Blazor draws the page after load and again when the circuit starts: a new column asks to be measured. Only child lists are watched,
    // so the attributes this script sets do not wake it.
    if (typeof MutationObserver !== 'undefined') {
        new MutationObserver(function (records) {
            for (var i = 0; i < records.length; i++) {
                var added = records[i].addedNodes;
                for (var j = 0; j < added.length; j++) {
                    var n = added[j];
                    if (n.nodeType === 1 && ((n.matches && n.matches('[data-fold="more"]')) || (n.querySelector && n.querySelector('[data-fold="more"]')))) { schedule(); return; }
                }
            }
        }).observe(document.body || document.documentElement, { childList: true, subtree: true });
    }
})(typeof window !== 'undefined' ? window : globalThis);
