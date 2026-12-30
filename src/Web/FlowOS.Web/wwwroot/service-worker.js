// SPDX-License-Identifier: Apache-2.0
// #3839 — app-shell caching with tenant-scoped offline behavior (docs/ui/blueprints/mobile-pwa-experience.md
// §Offline & Degraded-Network Behavior).
//
// Tenant-scoping is enforced by NEVER caching anything other than this fixed, tenant-agnostic
// static-asset allowlist. Every navigation (page) response and every non-GET request passes straight
// through to the network untouched — nothing server-rendered, nothing carrying tenant/user data, and
// nothing that could be a booking/payment mutation ever enters Cache Storage. That is a stronger
// guarantee than clearing a tenant-keyed cache on switch/sign-out: there is no tenant data in the
// cache to leak in the first place. Sign-out still purges every cache (see the 'message' handler
// below) as defense-in-depth, not as the load-bearing safety mechanism.
//
// ADR-0031 (#7506): this guarantee is about Cache Storage and is unchanged. The one place user data may sit on
// the device outside the browser's own session is an opt-in snapshot of the person's own schedule in
// IndexedDB, written by the page and never by this worker, off by default, with its own term and cleaning.
// The worker never writes, reads or serves it and never intercepts a data request or a navigation; the ONE thing it does is DELETE it
// when the page says the person signed out (CLEAR_CACHES below), because a sign-out must not wait for a page that may not load.
const CACHE_VERSION = new URL(self.location).searchParams.get('v') || '0';
const CACHE_NAME = 'flowos-shell-v1-' + CACHE_VERSION;

const OFFLINE_URL = '/offline.html';

// Precached at install. Tenant-agnostic app-shell assets only — mirrors AssetVersion.cs's
// VersionedAssets list plus icons/manifest/offline fallback. Fetched with {cache:'reload'} so
// install never seeds the shell from a stale HTTP-cache copy.
const SHELL_ASSETS = [
    OFFLINE_URL,
    '/manifest.webmanifest',
    '/favicon.ico',
    '/favicon-16.png',
    '/favicon-32.png',
    '/apple-touch-icon.png',
    '/icons/icon-192.png',
    '/icons/icon-512.png',
    '/icons/icon-maskable-192.png',
    '/icons/icon-maskable-512.png',
    '/css/app.css',
    '/css/radzen-theme.css',
    '/js/theme.js',
    '/js/offline-snapshot.js',
    '/js/offline.js',
    '/js/app.js',
    '/js/circuit-reconnect.js',
    '/js/sw-register.js',
];

// Same-origin path prefixes/exact paths this worker is allowed to cache. Anything not matched here
// (every API/data GET, every page navigation, every non-GET request) is never intercepted — see fetch
// handler below.
//
// #4752 — '/_framework/' is deliberately NOT in this list. Those requests go straight to the network
// (browser HTTP cache only), same as any other passthrough. The worker's own cache is versioned by
// CACHE_NAME/AssetVersion.Current and evicted wholesale on a version bump, which is fine for a
// hand-linked css/js/icon/font asset — but /_framework/blazor.web.js carries no fingerprint of its
// own and an address without a version is looked up with {ignoreSearch: true}, so a cached copy would keep being
// served, unversioned, until CACHE_NAME itself changed — and blazor.web.js was never one of the files
// that bumped it. A returning phone would then run a framework loader from a previous build against
// the current server: the circuit never starts, and because it never started, no reconnect-modal
// error appears either — just a blank white page.
const STATIC_PREFIXES = ['/css/', '/js/', '/icons/', '/fonts/'];
const STATIC_EXACT = new Set([
    OFFLINE_URL,
    '/manifest.webmanifest',
    '/favicon.ico',
    '/favicon-16.png',
    '/favicon-32.png',
    '/apple-touch-icon.png',
]);

function isCacheableStaticRequest(url) {
    if (url.origin !== self.location.origin) return false;
    if (STATIC_EXACT.has(url.pathname)) return true;
    return STATIC_PREFIXES.some((prefix) => url.pathname.startsWith(prefix));
}

// The server says `immutable` only when the version in the address is that of the file it sent (VersionedAssetCacheControl.cs). Any other
// answer holds the bytes of another build under this address, and is never stored.
function isPinned(response) {
    return /\bimmutable\b/.test(response.headers.get('Cache-Control') || '');
}

// The precached css/js are fetched with `?v=<this worker's version>`: the edge keys its cache on the query, so THAT url is the one that
// is always this build's file. They serve offline.html; a page links each file with a version of its own. The same file by its plain path is held at the edge for hours (`max-age=14400`, a
// `HIT` with an `age` of ~1.5 h measured on staging 2026-11-09): `{ cache: 'reload' }` only skips the BROWSER's cache, so an install
// that fetched `/css/app.css` seeded the new worker's cache with the previous build's stylesheet, which the lookup (ignoreSearch)
// then served for `app.css?v=<new>` — the new scoped bundle rendered against an old app.css and the round keys of the public pages
// lost their style. offline.html, the manifest and the icons are linked without a version, so they stay on their plain path.
function installUrl(path) {
    return path.startsWith('/css/') || path.startsWith('/js/') ? path + '?v=' + encodeURIComponent(CACHE_VERSION) : path;
}

self.addEventListener('install', (event) => {
    event.waitUntil(
        caches.open(CACHE_NAME).then((cache) =>
            cache.addAll(SHELL_ASSETS.map((path) => new Request(installUrl(path), { cache: 'reload' }))),
        ),
    );
    self.skipWaiting();
});

self.addEventListener('activate', (event) => {
    event.waitUntil(
        caches.keys().then((names) =>
            Promise.all(
                names
                    .filter((name) => name.startsWith('flowos-shell-') && name !== CACHE_NAME)
                    .map((name) => caches.delete(name)),
            ),
        ).then(() => self.clients.claim()),
    );
});

self.addEventListener('fetch', (event) => {
    const { request } = event;

    // Never intercept non-GET (booking/checkout/payment writes, logout, etc.): the browser's native
    // offline-navigation failure is the signal — no cached response, no optimistic confirmation.
    if (request.method !== 'GET') return;

    const url = new URL(request.url);

    if (request.mode === 'navigate') {
        event.respondWith(
            fetch(request).catch(() => caches.match(OFFLINE_URL, { cacheName: CACHE_NAME })),
        );
        return;
    }

    if (!isCacheableStaticRequest(url)) return; // API/data GET — network only, never cached.

    // #13884 — `?v=` is the version of THAT file, so a versioned request is answered only by the copy stored under the very same
    // address. Ignoring the query here answered `app.css?v=<new>` with the previous build's copy while the outgoing worker still
    // controlled the page, and the new markup rendered against old CSS for the life of that document (#6244, seen live on prod).
    // An address without a version (offline.html, the fonts) is looked up by its path: the precached css/js carry a query.
    const versioned = url.searchParams.get('v') !== null;

    event.respondWith(
        caches.match(request, { ignoreSearch: !versioned, cacheName: CACHE_NAME }).then((cached) => {
            if (cached) return cached;
            return fetch(request).then((response) => {
                if (response.ok && (!versioned || isPinned(response))) {
                    const copy = response.clone();
                    caches.open(CACHE_NAME).then((cache) => cache.put(request, copy));
                }
                return response;
            });
        }),
    );
});

// #7454/#7455 — Web Push (DEC-264 D22-P1/P4). The payload is the minimum the server sends
// (WebPushPayloadResolver): { title, body, url, tag }, optionally { actions:[{action,title}] }. The push
// carries NO other person's data — the SW only renders what arrived. `tag` makes a newer push about the
// SAME thing REPLACE the old one on the device (one fact, one notification), and lets the page close it
// once the action is resolved (the CLOSE_NOTIFICATION message below).
self.addEventListener('push', (event) => {
    let payload;
    try {
        payload = event.data ? event.data.json() : {};
    } catch {
        // A push with a body we cannot parse still deserves a visible notification rather than a silent drop
        // (a userVisibleOnly subscription must show one), so fall back to the raw text.
        payload = { body: event.data ? event.data.text() : '' };
    }

    const title = payload.title || 'FlowOS';
    const options = {
        body: payload.body || '',
        tag: payload.tag || undefined,
        // A re-push on the same tag replaces silently rather than buzzing again for the same fact.
        renotify: payload.tag ? false : undefined,
        icon: '/icons/icon-192.png',
        badge: '/icons/badge-96.png',
        data: { url: payload.url || '/me/feed' },
    };

    // At most ONE button (DEC-336 K-C3). Action buttons only where the platform supports them (iOS Safari does not render notification
    // actions): pass them only when the payload carries some AND the Notification API advertises support.
    if (Array.isArray(payload.actions) && payload.actions.length > 0 && 'actions' in Notification.prototype) {
        options.actions = payload.actions.slice(0, 1).map((a) => ({ action: a.action, title: a.title }));
    }

    event.waitUntil(self.registration.showNotification(title, options));
});

// A tap on the notification (or one of its action buttons) opens the screen the push named, reusing an
// already-open FlowOS tab when there is one rather than stacking another.
self.addEventListener('notificationclick', (event) => {
    event.notification.close();

    const url = (event.notification.data && event.notification.data.url) || '/me/feed';
    event.waitUntil(
        self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then((clients) => {
            for (const client of clients) {
                // Same-origin tab already open → focus it and route it to the target in-app.
                if (new URL(client.url).origin === self.location.origin && 'focus' in client) {
                    client.focus();
                    if ('navigate' in client) client.navigate(url).catch(() => {});
                    return;
                }
            }
            return self.clients.openWindow(url);
        }),
    );
});

// ADR-0031 — sign-out deletes the person's snapshot (the keys `snapshot:*`, `lastActor`, `scope` of the `flowos-offline` store; the device
// setting stays). Never deleteDatabase: an open page would block it, and never Clear-Site-Data, which would drop this worker and the push
// subscription with it. Any failure is swallowed — the page-side clearing and the snapshot's own term are the other two lines.
function clearOfflineSnapshot() {
    if (typeof indexedDB === 'undefined') return Promise.resolve();
    return new Promise((resolve) => {
        try {
            const open = indexedDB.open('flowos-offline', 1);
            // No database yet means nothing to delete: abort the creation instead of leaving an empty one behind.
            open.onupgradeneeded = () => open.transaction.abort();
            open.onerror = open.onblocked = () => resolve();
            open.onsuccess = () => {
                const db = open.result;
                const tx = db.transaction('kv', 'readwrite');
                const store = tx.objectStore('kv');
                const keys = store.getAllKeys();
                keys.onsuccess = () => {
                    keys.result
                        .filter((k) => typeof k === 'string' && (k.startsWith('snapshot:') || k === 'lastActor' || k === 'scope'))
                        .forEach((k) => store.delete(k));
                };
                tx.oncomplete = tx.onerror = tx.onabort = () => { db.close(); resolve(); };
            };
        } catch {
            resolve();
        }
    });
}

self.addEventListener('message', (event) => {
    if (!event.data) return;

    // Sign-out defense-in-depth purge — see sw-register.js. Harmless no-op given the design above (there
    // is never tenant data in these caches), kept explicit because the DoD calls for it directly.
    if (event.data.type === 'CLEAR_CACHES') {
        event.waitUntil(
            Promise.all([
                caches.keys().then((names) => Promise.all(names.map((name) => caches.delete(name)))),
                clearOfflineSnapshot(),
            ]),
        );
        return;
    }

    // #7455 — the page resolved the action a notification was about (the host confirmed the rental, the
    // student answered), so the device's standing notification for that fact is closed (D22-P4: "after the
    // decision the service worker closes it"). Keyed by the same `tag` the push carried.
    if (event.data.type === 'CLOSE_NOTIFICATION' && event.data.tag) {
        event.waitUntil(
            self.registration.getNotifications({ tag: event.data.tag }).then((list) => list.forEach((n) => n.close())),
        );
    }
});
