// SPDX-License-Identifier: Apache-2.0
// Password reveal toggle. Delegated on document so it survives Blazor
// InteractiveServer re-renders and works under CSP `script-src 'self'`
// (inline on* handlers are blocked, so the markup cannot call this directly).
document.addEventListener('click', function (e) {
    var btn = e.target.closest('.field-toggle-btn');
    if (btn === null)
        return;

    var id = btn.getAttribute('aria-controls');
    var input = id ? document.getElementById(id) : btn.previousElementSibling;
    if (input === null)
        return;

    var reveal = input.type === 'password';
    input.type = reveal ? 'text' : 'password';
    btn.setAttribute('aria-label', reveal ? 'Hide password' : 'Show password');
    btn.classList.toggle('pwd-revealed', reveal);
});

// Theme toggle on the static-SSR public surface (auth pages). Delegated for the same reason as the
// password toggle above; flips the stored theme via flowosTheme, which re-themes the document from
// <html> — the single [data-theme] carrier since #4129. The moon/sun glyph is swapped purely by CSS
// off the nearest [data-theme].
document.addEventListener('click', function (e) {
    var btn = e.target.closest('[data-theme-toggle]');
    if (btn === null || !window.flowosTheme)
        return;

    window.flowosTheme.set(window.flowosTheme.get() === 'dark' ? 'light' : 'dark');
});

// #7529 — «Скопіювати» on /error/500: the error code goes to the clipboard, and the button says so for two seconds.
// A static-SSR page has no circuit to do it, and the CSP forbids an inline handler, so it is delegated like the theme toggle.
document.addEventListener('click', function (e) {
    var btn = e.target.closest('[data-copy]');
    if (btn === null)
        return;

    var text = btn.getAttribute('data-copy');
    var done = function () {
        var was = btn.textContent;
        btn.textContent = btn.getAttribute('data-copied') || was;
        setTimeout(function () { btn.textContent = was; }, 2000);
    };

    if (navigator.clipboard && navigator.clipboard.writeText) {
        // Refused (no user activation, no permission): the button stays as it was, and nothing is left unhandled.
        navigator.clipboard.writeText(text).then(done).catch(function () { });
        return;
    }

    // Not a secure context (a LAN dev host over http): the async API is absent, so the old selection copy.
    var field = document.createElement('textarea');
    field.value = text;
    field.setAttribute('readonly', '');
    field.style.position = 'fixed';
    field.style.opacity = '0';
    document.body.appendChild(field);
    field.select();
    var copied = document.execCommand('copy');
    document.body.removeChild(field);
    if (copied)
        done();
});

// #2861 — the browser's IANA timezone (e.g. "Europe/Kyiv"), for quiet-hours capture. Falls back to "UTC"
// if the runtime cannot resolve one. Called from NotificationsSettingsBody via IJSRuntime.
window.flowosResolvedTimeZone = function () {
    try {
        return Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC';
    } catch {
        return 'UTC';
    }
};

// Read-only twin of flowosRequestPushPermission: the browser's current answer, never a prompt (the queue sheet only SAYS whether the offer can reach this device).
window.flowosPushPermission = function () {
    return 'Notification' in window ? Notification.permission : 'unsupported';
};
// #3841 — request browser push permission, but only when CALLED: contextually, after the person opts
// into a push-eligible notification category (NotificationsSettingsBody.OnToggleAsync). Never invoked on
// page load. A browser remembers its own permission decision until the person changes it in browser
// chrome, so an already-granted or already-denied permission is returned as-is, never re-prompted — the
// same consent hygiene the preference toggles it piggybacks on already follow. Wiring only (#3841 scope):
// no subscription is created, nothing is persisted — the returned string just tells Blazor the outcome.
window.flowosRequestPushPermission = function () {
    if (!('Notification' in window)) {
        return Promise.resolve('unsupported');
    }
    if (Notification.permission === 'granted') {
        // Already allowed — make sure this device actually has a live subscription (#7455), then report granted.
        return window.flowosEnsurePushSubscription().then(function () { return 'granted'; });
    }
    if (Notification.permission === 'denied') {
        return Promise.resolve('denied');
    }
    return Notification.requestPermission().then(function (outcome) {
        if (outcome === 'granted') {
            // Register the device the moment consent is given; the preference that triggered this is already saved.
            window.flowosEnsurePushSubscription().catch(function () {});
        }
        return outcome;
    });
};

// #7455 — turn the granted permission into a real Web-Push subscription and record it on the server
// (POST /api/push/subscribe → SubscribePush, #7454). Idempotent: an existing subscription is re-sent so a
// server that lost the row (or a rotated key) is healed. Returns a short status string for Blazor.
window.flowosEnsurePushSubscription = async function () {
    if (!('serviceWorker' in navigator) || !('PushManager' in window)) return 'unsupported';
    try {
        const registration = await navigator.serviceWorker.ready;

        // The server hands out the VAPID public key; 204 means the channel is not configured, so there is
        // nothing to subscribe to and we stop quietly.
        const keyResponse = await fetch('/api/push/key', { credentials: 'same-origin' });
        if (keyResponse.status !== 200) return 'not-configured';
        const { key } = await keyResponse.json();

        let subscription = await registration.pushManager.getSubscription();
        if (!subscription) {
            subscription = await registration.pushManager.subscribe({
                userVisibleOnly: true,
                applicationServerKey: urlBase64ToUint8Array(key),
            });
        }

        const json = subscription.toJSON();
        await fetch('/api/push/subscribe', {
            method: 'POST',
            credentials: 'same-origin',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
                endpoint: subscription.endpoint,
                p256dh: json.keys && json.keys.p256dh,
                auth: json.keys && json.keys.auth,
                device: (navigator.userAgent || '').slice(0, 256),
            }),
        });
        return 'subscribed';
    } catch {
        return 'error';
    }
};

// #10677 — called once when a signed-in person's app starts (PushSubscriptionKeeper). With the permission already granted (a reinstall, or granted in the browser's own settings) it makes sure this
// device has a live subscription, with no visit to settings; once per browser session, so a navigation or a new circuit does not repeat the round trip. Anything other than «granted» does nothing:
// it never asks for the permission.
window.flowosEnsurePushOnStart = function () {
    if (!('Notification' in window) || Notification.permission !== 'granted') return Promise.resolve('skipped');
    try {
        if (sessionStorage.getItem('flowos.push.ensured') === '1') return Promise.resolve('already');
    } catch { /* storage blocked: ensure anyway */ }

    return window.flowosEnsurePushSubscription().then(function (status) {
        if (status === 'subscribed') {
            try { sessionStorage.setItem('flowos.push.ensured', '1'); } catch { /* ignore */ }
        }
        return status;
    });
};

// A VAPID key is base64url; PushManager.subscribe wants the raw bytes.
function urlBase64ToUint8Array(base64) {
    const padding = '='.repeat((4 - (base64.length % 4)) % 4);
    const normalised = (base64 + padding).replace(/-/g, '+').replace(/_/g, '/');
    const raw = atob(normalised);
    const bytes = new Uint8Array(raw.length);
    for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i);
    return bytes;
}

// #7455 — on iOS, Web Push works only for a PWA added to the home screen (iOS 16.4+). The settings row
// shows a hint for exactly that case: an iPhone/iPad that is NOT already running as a standalone PWA.
window.flowosNeedsIosHomeScreenHint = function () {
    const ua = navigator.userAgent || '';
    const isIos = /iPhone|iPad|iPod/.test(ua) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
    if (!isIos) return false;
    const standalone = window.navigator.standalone === true
        || (window.matchMedia && window.matchMedia('(display-mode: standalone)').matches);
    return !standalone;
};

// #10677 layer 2 — what this device can say about push, in one word, for the settings row and the «Потребує дії» row:
//   'unsupported' (no Notification/serviceWorker/PushManager) · 'ios-tab' (an iPhone in a Safari tab: push exists only in the app from the home screen, and only on a gesture) ·
//   'granted' · 'denied' (switched off in the phone's own settings — the page cannot ask again) · 'default' (not decided yet — the one state where a tap may ask).
window.flowosPushState = function () {
    if (window.flowosNeedsIosHomeScreenHint()) return 'ios-tab';
    if (!('Notification' in window) || !('serviceWorker' in navigator) || !('PushManager' in window)) return 'unsupported';
    return Notification.permission;
};

// #10677 layer 2b — the «Потребує дії» row about notifications is hidden for good on this device once the person swipes it away (a per-device choice, so localStorage, not the account).
// Called with no argument it answers whether it is hidden; with `true` it hides it. Storage blocked → «not hidden» (the row shows again next time, nothing breaks).
window.flowosPushTodoHidden = function (hide) {
    try {
        if (hide === true) { localStorage.setItem('flowos.push.todo.hidden', '1'); return true; }
        return localStorage.getItem('flowos.push.todo.hidden') === '1';
    } catch { return hide === true; }
};

// #7460 (D24-P1) — the person's «Не зараз» to «Сповістити, коли … відповість?» is a per-device choice (push is per device), kept with its date in localStorage so the ask is not repeated within 30 days.
// Called with no argument it answers the epoch-ms of the last refusal (null if none); with `true` it records one now. Storage blocked → «no refusal» (the ask may repeat, nothing breaks).
window.flowosPushAskDeclinedAt = function (decline) {
    try {
        if (decline === true) { localStorage.setItem('flowos.push.ask.declinedAt', String(Date.now())); return Date.now(); }
        const raw = localStorage.getItem('flowos.push.ask.declinedAt');
        const at = raw === null ? NaN : Number(raw);
        return Number.isFinite(at) ? at : null;
    } catch { return decline === true ? Date.now() : null; }
};

// #3303 — land the horizontal photo drum (<Gallery>) on its FOCUS tile, the same logic feed-focus.js
// (#2283) uses for the vertical Стрічка drum and FlowRing uses for the tab ring: a designated cell is
// centred at rest, its neighbours peeking to either side (component-canon §6a) — never flush-left, never
// necessarily the first. Which cell is the focus is marked in the markup (`data-gallery-focus`), exactly
// as the feed marks `data-fd-now`; today the Gallery marks its middle tile, and the practitioner-chosen
// "default photo" feature will later mark that one instead — same attribute, same code here.
//
// Positioning mirrors feed-focus.js in two ways that matter. It reads LAYOUT geometry (offsetLeft /
// offsetWidth), never getBoundingClientRect: the tiles carry a scroll-timeline translateZ, so their
// client rects are the projected, foreshortened boxes and scrolling by those lands short. And it is
// always INSTANT — a centred focus is the drum's rest state, not a motion to animate. The .gallery
// element is itself the overflow-x scroller, so (unlike the vertical feed) there is no ancestor to walk.
//
// There is no pure-CSS way to set an initial scroll offset (the 42% side padding only lands a tile
// dead-centre at one exact width, and browsers do not initial-snap), so it lives in this self-hosted
// external script — NOT an inline <script> the CSP would strip (#602). An observer (rather than the
// feed's per-component JS-interop) keeps this shared, interop-free presentational component unchanged
// bar one data attribute, and re-runs across Blazor Server's post-connect render and any re-render.
(function () {
    var centred = new WeakSet();
    var scrollBound = new WeakSet();

    // #3381 — a plain desktop mouse has no horizontal wheel and no trackpad swipe, so the ONLY way it
    // could move `.gallery`'s overflow-x:auto content was the native scrollbar thumb. #3355 hid that
    // scrollbar by name (`.scroll-chrome-none`, so the drum's edge mask isn't cut by scrollbar chrome)
    // without adding a replacement affordance — so a mouse-only desktop user was left with NO way to
    // scroll the drum at all. Trackpad/touch users were unaffected (a horizontal swipe already reports
    // deltaX directly). Two handlers restore the affordance without bringing back visible chrome:
    // vertical-wheel-to-horizontal-scroll (the common "wheel over a horizontal carousel" convention),
    // and click-and-drag (pointer capture, so the drag continues even if the pointer leaves the drum).
    function bindScroll(gallery) {
        if (scrollBound.has(gallery)) return;
        scrollBound.add(gallery);

        gallery.addEventListener('wheel', function (e) {
            // Only take over when there is horizontal room and the gesture is vertical-dominant — a
            // trackpad's own horizontal delta (deltaX) is left alone, since it already scrolls the
            // element natively and redirecting it too would double the movement.
            if (gallery.scrollWidth <= gallery.clientWidth) return;
            if (Math.abs(e.deltaX) >= Math.abs(e.deltaY)) return;
            gallery.scrollLeft += e.deltaY;
            e.preventDefault();
        }, { passive: false });

        var dragging = false;
        var startX = 0;
        var startScrollLeft = 0;

        gallery.addEventListener('pointerdown', function (e) {
            if (e.button !== 0 || gallery.scrollWidth <= gallery.clientWidth) return;
            // #5542 — a press starting on a real control (.gallery-remove-btn / .gallery-default-chip)
            // must not be captured for dragging: setPointerCapture retargets the compatibility mouse
            // events too, so the eventual click synthesizes against whatever element HOLDS capture
            // (this gallery) rather than the button the pointer is actually over — elementFromPoint at
            // the release coordinates still (correctly) names the button, which is what made this look
            // like a compositor hit-testing bug rather than the drag-capture it actually is. Letting the
            // press through here costs nothing: a drag that starts on a button and then moves is rare,
            // and the drum is still draggable from anywhere else on the tile.
            if (e.target.closest('button')) return;
            dragging = true;
            startX = e.clientX;
            startScrollLeft = gallery.scrollLeft;
            gallery.setPointerCapture(e.pointerId);
        });

        gallery.addEventListener('pointermove', function (e) {
            if (!dragging) return;
            gallery.scrollLeft = startScrollLeft - (e.clientX - startX);
            e.preventDefault();
        });

        function endDrag(e) {
            if (!dragging) return;
            dragging = false;
            if (gallery.hasPointerCapture(e.pointerId)) gallery.releasePointerCapture(e.pointerId);
        }
        gallery.addEventListener('pointerup', endDrag);
        gallery.addEventListener('pointercancel', endDrag);
    }

    // Untransformed left of an element, summed up the offsetParent chain — the horizontal twin of
    // feed-focus.js's layoutTop. The DIFFERENCE of two such sums cancels whatever common ancestor the
    // chains share, so the cell's offset is correct whether or not `.gallery` is the positioned
    // offsetParent. It is static today, so this reduces to a raw cell.offsetLeft; the chain form matches
    // feed-focus and stays correct if a positioned wrapper is ever added between the drum and the cell.
    // offsetLeft is to the offsetParent's PADDING edge, so each hop adds that parent's left border.
    function layoutLeft(el) {
        var x = 0;
        for (var n = el; n; n = n.offsetParent) {
            x += n.offsetLeft;
            if (n.offsetParent) x += n.offsetParent.clientLeft;
        }
        return x;
    }

    function centreFocus(gallery) {
        // Fall back to the first cell only if nothing is marked, so a drum is never left flush-left.
        var cell = gallery.querySelector('.gallery-cell[data-gallery-focus]')
            || gallery.querySelector('.gallery-cell');
        if (!cell) return;
        // Set the focus cell's centre exactly under the scrollport's centre. A negative result is clamped
        // to 0 by the browser (nothing to scroll on a drum narrower than its port). `scroll-snap-type: x
        // mandatory` then re-snaps by up to ~half the 12px inter-tile gap (a Chromium flex-gap +
        // snap-align:center quirk), so the rest lands within a few px of dead-centre — on the focus tile,
        // which is the point. We do not fight the snap: it is what makes the drum feel right when scrolled.
        var left = layoutLeft(cell) - layoutLeft(gallery) + cell.offsetWidth / 2 - gallery.clientWidth / 2;
        gallery.scrollLeft = left;
    }

    function centreOnce(gallery) {
        if (centred.has(gallery)) return;
        centred.add(gallery);
        // Measure after layout so offsetLeft/clientWidth are real; the thumbs are fixed-size so this
        // does not wait on image decode.
        requestAnimationFrame(function () { centreFocus(gallery); });
    }

    function scan(root) {
        if (!root || root.nodeType !== 1) return;
        if (root.classList && root.classList.contains('gallery')) { centreOnce(root); bindScroll(root); }
        var found = root.querySelectorAll ? root.querySelectorAll('.gallery') : [];
        for (var i = 0; i < found.length; i++) { centreOnce(found[i]); bindScroll(found[i]); }
    }

    // The drum is rendered by Blazor AFTER this script runs (post-connect), so watch for it being added.
    var observer = new MutationObserver(function (mutations) {
        for (var i = 0; i < mutations.length; i++) {
            var added = mutations[i].addedNodes;
            for (var j = 0; j < added.length; j++) scan(added[j]);
        }
    });
    observer.observe(document.documentElement, { childList: true, subtree: true });

    // A width change moves the centre, so re-centre every drum currently on the page (the resting tile,
    // not wherever the person last scrolled — a resize is a layout reset, not an interaction).
    var pending = false;
    window.addEventListener('resize', function () {
        if (pending) return;
        pending = true;
        requestAnimationFrame(function () {
            pending = false;
            var galleries = document.querySelectorAll('.gallery');
            for (var i = 0; i < galleries.length; i++) centreFocus(galleries[i]);
        });
    });

    // Cover a drum already in the DOM when this runs (enhanced-nav / prerender).
    scan(document.documentElement);
})();

// DisciplineMultiSelect's select-all row (component-canon §2, FlowOS#4104): `indeterminate` is a
// DOM-only property, no HTML attribute exists for it, so Blazor can't set it from markup. A named
// window function rather than an inline eval string, per CSP `script-src 'self'` (#602).
window.flowosSetIndeterminate = function (el, value) {
    if (el) el.indeterminate = value;
};

// #5236 — the new-account gate's confirm key lives in the SHELL dock (ShellDockState), which renders
// its own <button> and knows nothing about this page's form. The key therefore submits the form the
// only way a detached control can: by asking the form itself. `requestSubmit` rather than `submit` so
// the browser still runs constraint validation — a required field must still refuse.
//
// A named window function rather than an inline eval string, per CSP `script-src 'self'` (#602).
// #8497 — the BecomeTeacher sheet puts its confirm key in the dock on a phone and in its own panel from 1024 px; the circuit
// cannot see the viewport, so it asks.
window.flowosIsNarrow = function () {
    return window.matchMedia('(max-width: 1023.98px)').matches;
};

window.flowosSubmitForm = function (id) {
    var form = document.getElementById(id);
    if (form) form.requestSubmit();
};
