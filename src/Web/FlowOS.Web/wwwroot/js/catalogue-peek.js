// SPDX-License-Identifier: Apache-2.0
// #13234 — a name in the class catalogue (`a[data-peek]`) opens a preview on a plain click. A click with a modifier asks for a new tab or window:
// it is kept from the circuit, whose handler would cancel it, so the browser follows the link itself.
(function () {
    'use strict';
    window.addEventListener('click', function (event) {
        if ((event.ctrlKey || event.metaKey || event.shiftKey) && event.target instanceof Element && event.target.closest('a[data-peek]')) {
            event.stopPropagation();
        }
    }, true);
})();
