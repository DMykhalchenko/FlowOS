// SPDX-License-Identifier: Apache-2.0
// The scripts of FlowSegmented, a file of their own so that the app loads them too (#13973).
// FlowSegmented (D52-K10): the arrow keys choose the next segment and the focus follows it — Blazor re-renders the buttons, the browser keeps the old one focused otherwise.
// #10923 — the raised pill of the view switch sits under the chosen cell as MEASURED, not as an equal slot: the cells are as wide as their labels (a system text scale, a long label), and a switch that does
// not fit its box scrolls, keeping the chosen cell in view. Re-measured when the group or a cell changes size. The custom properties are set through CSSOM (a style ATTRIBUTE in markup is refused by CSP).
window.flowSegmentedPlace = function (group) {
    if (!group) return;
    var place = function () {
        var on = group.querySelector('.seg-item.seg-on');
        if (!on) return;
        group.style.setProperty('--seg-x', on.offsetLeft + 'px');
        group.style.setProperty('--seg-w', on.offsetWidth + 'px');
        if (group.scrollWidth > group.clientWidth) {
            var left = on.offsetLeft - 8;
            var right = on.offsetLeft + on.offsetWidth + 8;
            if (left < group.scrollLeft) group.scrollLeft = Math.max(0, left);
            else if (right > group.scrollLeft + group.clientWidth) group.scrollLeft = right - group.clientWidth;
        }
    };
    place();
    if (!group._flowSegObserver && typeof ResizeObserver !== 'undefined') {
        var observer = new ResizeObserver(place);
        observer.observe(group);
        group.querySelectorAll('.seg-item').forEach(function (item) { observer.observe(item); });
        group._flowSegObserver = observer;
    }
};

window.flowSegmentedFocus = function (group, index) {
    if (!group) return;
    var radios = group.querySelectorAll('[role="radio"]');
    if (radios[index]) radios[index].focus();
};
