// SPDX-License-Identifier: Apache-2.0
// TRC-LANDING-FIX-001 — scroll reveal via IntersectionObserver.
// CSS animation-timeline:view() was removed: it does not fire reliably under Blazor Server SSR
// (hydration ordering races the scroll timeline). Without JS, .lp-scroll elements remain fully
// visible — motion is purely additive. The .lp-scroll-init sentinel on <main> gates the hidden
// baseline so the page is never blank when the observer hasn't run yet.
(function () {
    function initScrollReveal() {
        var main = document.getElementById('lp-main');
        if (!main || !('IntersectionObserver' in window)) return;
        if (main.classList.contains('lp-scroll-init')) {
            // Re-navigation: remove lp-revealed from all, re-observe.
            main.querySelectorAll('.lp-scroll').forEach(function (el) {
                el.classList.remove('lp-revealed');
            });
        }
        main.classList.add('lp-scroll-init');
        var io = new IntersectionObserver(function (entries) {
            entries.forEach(function (e) {
                if (e.isIntersecting) {
                    e.target.classList.add('lp-revealed');
                    io.unobserve(e.target);
                }
            });
        }, { threshold: 0.06, rootMargin: '0px 0px -30px 0px' });
        main.querySelectorAll('.lp-scroll').forEach(function (el) { io.observe(el); });
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initScrollReveal);
    } else {
        initScrollReveal();
    }
    document.addEventListener('blazor:navigated', initScrollReveal);
}());
