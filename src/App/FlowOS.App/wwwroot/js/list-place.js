// SPDX-License-Identifier: Apache-2.0
/* global document, getComputedStyle, window -- the page of the web view */
// #13973 — a list keeps its place while a sheet lies over it. On a phone the open sheet folds the list into a short band (FlowMasterDetail), so the page has nothing left to scroll and forgets
// where the reader was. The place is taken before the sheet opens, shown in the band, and given back when the sheet closes.
(function () {
    let place = null;
    const page = function () { return document.querySelector('.sh-main'); };

    window.flowosListPlace = {
        keep: function () {
            const main = page();
            place = main ? main.scrollTop : null;
        },
        show: function () {
            const band = document.querySelector('.sh-main .fmd--sheet.fmd-detail-open > .fmd-master');
            // Beside the list, on a wide screen, the sheet folds nothing.
            if (place !== null && band && getComputedStyle(band).overflowY === 'hidden') band.scrollTop = place;
        },
        giveBack: function () {
            const main = page();
            if (place !== null && main) main.scrollTop = place;
            place = null;
        },
        // A page that is drawn at once never leaves the scroller short, so it would open where the page before it was left.
        top: function () {
            const main = page();
            if (main) main.scrollTop = 0;
        },
        // How far back in the history the list stands that this page was opened from, when only its own pages lie between; 0 when it is not there. The history is asked, not the page: a page is made anew each time the person comes back to it.
        stepsTo: function (list) {
            const history = window.navigation;
            if (!history || !history.currentEntry) return 0;
            const steps = history.entries();
            const here = history.currentEntry.index;
            for (let i = here - 1; i >= 0; i--) {
                const path = (steps[i].url || '').replace(/^[^/]*\/\/[^/]*/, '').split(/[?#]/)[0];
                if (path === list) return i - here;
                if (!path.startsWith(list + '/')) return 0;
            }
            return 0;
        },
    };
})();
