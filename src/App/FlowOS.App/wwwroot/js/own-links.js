// SPDX-License-Identifier: Apache-2.0
/* global document, location -- the page of the web view */
// A link of the product to a new tab (target="_blank", the policy in «Додати дитину», #13905): the web view hands a new tab straight to the browser with its own address, https://0.0.0.1/…,
// which leads nowhere. Without the target it is a link like any other, so the router decides whether the app has the page or the web does (Routes.razor). A link to another site keeps its new tab.
document.addEventListener('click', function (event) {
    const link = event.target.closest ? event.target.closest('a[target]') : null;
    if (link && link.origin === location.origin)
        link.removeAttribute('target');
}, true);
