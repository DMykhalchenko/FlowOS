// SPDX-License-Identifier: Apache-2.0
/* global document, location -- the page of the web view */
// A link of the product to a new tab (target="_blank", the policy in «Додати дитину», #13905): the web view hands a new tab straight to the browser with its own address, https://0.0.0.1/…,
// which leads nowhere. Without the target it is a link like any other, so the router decides whether the app has the page or the web does (Routes.razor). A link to another site keeps its new tab.
document.addEventListener('click', function (event) {
    const link = event.target.closest ? event.target.closest('a[target]') : null;
    if (link && link.origin === location.origin)
        link.removeAttribute('target');
}, true);

// A link to a part of the open page (the section keys of a teacher's page, #13988) moves the page and is no step of its own: in the app «back» leaves the page, and it must not first walk the parts that were looked at.
document.addEventListener('click', function (event) {
    const link = event.target.closest ? event.target.closest('a[href*="#"]') : null;
    if (!link || event.defaultPrevented || !link.hash || link.origin !== location.origin || link.pathname !== location.pathname || link.search !== location.search)
        return;

    const part = document.getElementById(decodeURIComponent(link.hash.slice(1)));
    if (!part)
        return;

    event.preventDefault();
    part.scrollIntoView();
}, true);
