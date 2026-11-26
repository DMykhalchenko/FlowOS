// SPDX-License-Identifier: Apache-2.0
// ADR-0031 / #11319 — the person's OWN upcoming schedule, kept on this device in IndexedDB (never in Cache Storage), so the installed app
// can show it with no connection. Off until the person switches it on, per device AND per actor (`enabled:<actorId>`: the switch of one account is not the
// switch of the next account on a shared phone, and a second account turning it on does not turn off the first). The page writes; the worker never intercepts a data request.
//
// What is kept: title, start, end, the place as the screen shows it, the status, the studio or teacher name, the tenant it came from.
// Nothing else survives the whitelist below, so a field added to a DTO later is not stored by accident (money, contacts, join links).
// The record carries expiresAt = min(now + 7 days, the session end the server passed — the auth cookie is HttpOnly, the page cannot read it),
// and a snapshot whose `lastActor` record is missing or names another actor is deleted, never drawn.
(function (root) {
    'use strict';

    var DB_NAME = 'flowos-offline';
    var STORE = 'kv';
    var DAY_MS = 24 * 60 * 60 * 1000;
    var TERM_MS = 7 * DAY_MS;
    var HORIZON_MS = 14 * DAY_MS;
    var MAX_ENTRIES = 30;
    var SNAPSHOT_PREFIX = 'snapshot:';
    var LAST_ACTOR = 'lastActor';
    var ENABLED_PREFIX = 'enabled:';
    var OFFER_SEEN_PREFIX = 'offerSeen:';
    var OFFER_DONE_PREFIX = 'offerDone:';
    var OFFER_WINDOW_MS = 30 * DAY_MS;
    var SCOPE = 'scope';
    var FIELDS = ['title', 'startUtc', 'endUtc', 'place', 'format', 'status', 'organizer', 'tenantId'];

    var clock = function () { return Date.now(); };
    var backend = null;

    // ── the IndexedDB backend: one object store of key → value, every change of hands in ONE transaction ──
    function openDb() {
        return new Promise(function (resolve, reject) {
            var req = root.indexedDB.open(DB_NAME, 1);
            req.onupgradeneeded = function () { req.result.createObjectStore(STORE); };
            req.onsuccess = function () { resolve(req.result); };
            req.onerror = function () { reject(req.error); };
        });
    }

    function idbBackend() {
        function run(mode, work) {
            return openDb().then(function (db) {
                return new Promise(function (resolve, reject) {
                    var tx = db.transaction(STORE, mode);
                    var store = tx.objectStore(STORE);
                    var result = work(store);
                    tx.oncomplete = function () { db.close(); resolve(result.value); };
                    tx.onerror = tx.onabort = function () { db.close(); reject(tx.error); };
                });
            });
        }
        return {
            getAll: function () {
                var out = {};
                return run('readonly', function (store) {
                    var box = { value: out };
                    var cursor = store.openCursor();
                    cursor.onsuccess = function () {
                        var c = cursor.result;
                        if (c) { out[c.key] = c.value; c.continue(); }
                    };
                    return box;
                });
            },
            apply: function (deletes, puts) {
                return run('readwrite', function (store) {
                    deletes.forEach(function (k) { store.delete(k); });
                    Object.keys(puts).forEach(function (k) { store.put(puts[k], k); });
                    return { value: true };
                });
            },
            clear: function () {
                return run('readwrite', function (store) { store.clear(); return { value: true }; });
            }
        };
    }

    function be() {
        if (backend) return backend;
        if (!root.indexedDB) return null;
        backend = idbBackend();
        return backend;
    }

    function safe(fn, fallback) {
        try {
            var b = be();
            if (!b) return Promise.resolve(fallback);
            return Promise.resolve(fn(b)).catch(function () { return fallback; });
        } catch {
            return Promise.resolve(fallback);
        }
    }

    function snapshotKeys(all) {
        return Object.keys(all).filter(function (k) { return k.indexOf(SNAPSHOT_PREFIX) === 0; });
    }

    // The data of the person, not the choice: what a sign-out, a change of actor, a space switch and an expiry remove.
    function dropSnapshots(b, all) {
        var doomed = snapshotKeys(all);
        if (all[LAST_ACTOR] !== undefined) doomed.push(LAST_ACTOR);
        if (all[SCOPE] !== undefined) doomed.push(SCOPE);
        return doomed.length === 0 ? Promise.resolve(true) : b.apply(doomed, {});
    }

    function clean(entries, now) {
        var out = [];
        (Array.isArray(entries) ? entries : []).forEach(function (raw) {
            if (!raw || typeof raw !== 'object') return;
            var e = {};
            FIELDS.forEach(function (f) { if (typeof raw[f] === 'string') e[f] = raw[f]; });
            var start = Date.parse(e.startUtc);
            if (isNaN(start) || start < now || start > now + HORIZON_MS) return;
            out.push({ at: start, entry: e });
        });
        // #11449 — the start, then the end, title and place: two classes of one start keep one order whatever order the page gave them in.
        function compare(x, y) { return x < y ? -1 : x > y ? 1 : 0; }
        out.sort(function (a, b) {
            return a.at - b.at || compare(a.entry.endUtc || '', b.entry.endUtc || '') || compare(a.entry.title || '', b.entry.title || '')
                || compare(a.entry.place || '', b.entry.place || '');
        });
        return out.slice(0, MAX_ENTRIES).map(function (x) { return x.entry; });
    }

    // ── the API ──
    function isEnabled(actorId) {
        return safe(function (b) {
            return b.getAll().then(function (all) { return !!actorId && all[ENABLED_PREFIX + actorId] !== undefined; });
        }, false);
    }

    // Switching OFF deletes the snapshot on the spot, and with it the choice.
    function setEnabled(actorId, on) {
        return safe(function (b) {
            if (!actorId) return false;
            // Switching on also ends the one-time offer for this actor on this device; switching off does not bring it back.
            if (on) return b.apply([], (function () { var p = {}; p[ENABLED_PREFIX + actorId] = true; p[OFFER_DONE_PREFIX + actorId] = true; return p; })());
            return b.getAll().then(function (all) { return b.apply(snapshotKeys(all).concat([LAST_ACTOR, SCOPE, ENABLED_PREFIX + actorId]), {}); });
        }, false);
    }

    // Replaces, never appends. Fails closed: no actor, no usable session end, or the switch off → nothing is written.
    function write(actorId, scope, entries, sessionEndsAtUtc) {
        return safe(function (b) {
            var now = clock();
            var sessionEnd = Date.parse(sessionEndsAtUtc);
            if (!actorId || isNaN(sessionEnd) || sessionEnd <= now) return false;
            return b.getAll().then(function (all) {
                if (all[ENABLED_PREFIX + actorId] === undefined) return false;
                var puts = {};
                puts[SNAPSHOT_PREFIX + actorId] = {
                    actorId: actorId,
                    writtenAt: now,
                    expiresAt: Math.min(now + TERM_MS, sessionEnd),
                    entries: clean(entries, now)
                };
                puts[LAST_ACTOR] = { actorId: actorId };
                puts[SCOPE] = String(scope || '');
                var stale = snapshotKeys(all).filter(function (k) { return k !== SNAPSHOT_PREFIX + actorId; });
                return b.apply(stale, puts);
            });
        }, false);
    }

    // What the offline page draws: null whenever the snapshot may not be shown (no record of whose it is, someone else's, expired).
    function read() {
        return safe(function (b) {
            return b.getAll().then(function (all) {
                var snaps = snapshotKeys(all);
                if (snaps.length === 0) return null;
                var last = all[LAST_ACTOR];
                var snap = last && all[SNAPSHOT_PREFIX + last.actorId];
                var now = clock();
                if (!snap || snap.actorId !== last.actorId || !(snap.expiresAt > now)) {
                    return dropSnapshots(b, all).then(function () { return null; });
                }
                return { actorId: snap.actorId, writtenAt: snap.writtenAt, expiresAt: snap.expiresAt, entries: clean(snap.entries, now) };
            });
        }, null);
    }

    // Called on every live load: a different actor than the one the snapshot was written for, or another scope (a switch of the active
    // space or of the facet), removes what is stored; the next live load refills it.
    function sync(actorId, scope) {
        return safe(function (b) {
            return b.getAll().then(function (all) {
                var last = all[LAST_ACTOR];
                var otherActor = last && last.actorId !== actorId;
                var otherScope = all[SCOPE] !== undefined && all[SCOPE] !== String(scope || '');
                if (otherActor || otherScope) return dropSnapshots(b, all);
                return true;
            });
        }, false);
    }

    // The one-time offer of an INSTALLED PWA («Розклад без інтернету · Увімкнути» in «Потребує дії»): shown while the switch was never turned on and for 30 days
    // from the first time it was drawn, then gone for good on this device. A browser tab never sees it. The first sight is stamped here, so the 30 days run
    // from what the person saw, not from a deploy.
    function isInstalled() {
        try {
            return !!(root.matchMedia && root.matchMedia('(display-mode: standalone)').matches) || (root.navigator && root.navigator.standalone === true);
        } catch {
            return false;
        }
    }

    function offer(actorId) {
        return safe(function (b) {
            if (!actorId || !isInstalled()) return false;
            return b.getAll().then(function (all) {
                if (all[OFFER_DONE_PREFIX + actorId] !== undefined || all[ENABLED_PREFIX + actorId] !== undefined) return false;
                var seen = all[OFFER_SEEN_PREFIX + actorId];
                var now = clock();
                if (seen === undefined) {
                    var put = {};
                    put[OFFER_SEEN_PREFIX + actorId] = now;
                    return b.apply([], put).then(function () { return true; });
                }
                return now - seen < OFFER_WINDOW_MS;
            });
        }, false);
    }

    function clearSnapshot() {
        return safe(function (b) { return b.getAll().then(function (all) { return dropSnapshots(b, all); }); }, false);
    }

    // Erasure of the account on this device: the snapshot and the choice with it.
    function clearAll() {
        return safe(function (b) { return b.clear(); }, false);
    }

    // sign-out: AccountEndpoints.HandleLogout redirects to /account/sign-in?signedOut=1 — the same message that tells the worker to purge.
    function handleLocation(search) {
        return /[?&]signedOut=1(&|$)/.test(search || '') ? clearSnapshot() : Promise.resolve(false);
    }
    if (root.location) handleLocation(root.location.search);

    root.flowosOfflineSnapshot = {
        isEnabled: isEnabled,
        setEnabled: setEnabled,
        offer: offer,
        isInstalled: isInstalled,
        write: write,
        read: read,
        sync: sync,
        clearSnapshot: clearSnapshot,
        clearAll: clearAll,
        handleLocation: handleLocation,
        limits: { termMs: TERM_MS, horizonMs: HORIZON_MS, maxEntries: MAX_ENTRIES },
        useBackend: function (b) { backend = b; },
        useClock: function (fn) { clock = fn; }
    };
})(typeof globalThis !== 'undefined' ? globalThis : this);
