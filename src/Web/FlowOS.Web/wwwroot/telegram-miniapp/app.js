// SPDX-License-Identifier: Apache-2.0
// FlowOS Telegram Mini App.
//
// Slice 1 (#2971) authenticated the person Telegram already knows and told them where they stand.
// Slice 2 (#3052) makes the screen worth opening: it answers "what have I got coming up here?" —
// the only question this surface exists to answer. Everything else hands off to the web app, per
// docs/ui/blueprints/telegram-experience.md → Allowed and Web-Only Actions.
//
// Canon: docs/ui/pages/telegram-miniapp/{spec.md, mockup.html}. Read it before changing behaviour
// here — several decisions below look arbitrary and are not.
(function () {
    'use strict';

    var TEXT = {
        outsideTelegram: {
            title: 'Відкрийте це в Telegram',
            body: 'Ця сторінка — міні-застосунок FlowOS. Вона отримує дані про вас від самого Telegram, ' +
                  'тож у звичайному браузері їй нема з чим працювати. Відкрийте її з чату з ботом студії.'
        },
        misconfigured: {
            title: 'Застосунок не налаштований',
            body: 'Посилання на міні-застосунок не містить студії, тож ми не знаємо, від чийого імені ' +
                  'вітати. Це помилка налаштування на боці студії, а не ваша — скажіть про неї адміністратору.'
        },
        authFailed: {
            title: 'Не вдалося увійти',
            body: 'Telegram передав дані, які ми не змогли підтвердити. Спробуйте закрити й відкрити ' +
                  'застосунок ще раз — підпис Telegram діє лише кілька хвилин.'
        },
        notLinked: {
            title: 'Цей Telegram ще не підключено',
            body: 'Ми не знаємо, кому з FlowOS належить цей Telegram, тож поки не можемо показати ваші ' +
                  'записи. Підключення робиться один раз і займає хвилину.',
            hint: 'Натисніть «Відкрити FlowOS» нижче — це відкриє розділ Сповіщення. Там натисніть ' +
                  '«Підключити Telegram»: зʼявиться кнопка, яка поверне вас у цей чат і завершить підключення.'
        },
        empty: {
            title: 'Найближчих записів немає',
            body: 'Коли ви запишетесь на заняття, воно зʼявиться тут — і нагадування прийде в цей чат.'
        },
        listError: {
            title: 'Не вдалося завантажити записи',
            body: 'Схоже, звʼязок пропав. Записи нікуди не зникли — спробуйте ще раз.'
        },
        stale: 'Не вдалося оновити — показано останні відомі записи.'
    };

    // Same origin the bundle was served from, never a literal: this file ships to staging AND
    // production from one image, so a hardcoded host would send half the users to the wrong place.
    var WEB_URL = window.location.origin + '/';

    // #4500 — the notLinked handoff's whole purpose is to reach the Telegram connect action, which
    // lives on the notifications tab. `/me/settings` (not `/practitioner/settings` or `/admin/settings`)
    // is the target because it is the one settings route with no role policy — [Authorize] only — so it
    // resolves for a student, a practitioner or a host alike, before we know which one this person will
    // turn out to be (that is exactly what "not linked yet" means). The site root left every visitor to
    // find this tab by hand, on a phone, per #4500's own reproduction.
    var NOTIFICATIONS_SETTINGS_URL = window.location.origin + '/me/settings?active=notifications';
    var SKELETON_DELAY_MS = 150;   // a fast response must never flash a skeleton
    var SKELETON_ROWS = 3;

    var el = {
        state: document.getElementById('state'),
        panel: document.getElementById('panel'),
        title: document.getElementById('title'),
        body: document.getElementById('body'),
        hint: document.getElementById('hint'),
        list: document.getElementById('commitments'),
        listmsgT: document.getElementById('listmsg-t'),
        listmsgB: document.getElementById('listmsg-b'),
        greeting: document.getElementById('greeting'),
        stale: document.getElementById('stale'),
        rows: document.getElementById('rows'),
        listmsg: document.getElementById('listmsg'),
        retry: document.getElementById('retry'),
        openweb: document.getElementById('openweb'),
        root: document.getElementById('root')
    };

    function showMessage(title, body, hint) {
        el.title.textContent = title;
        el.body.textContent = body;

        if (hint) {
            el.hint.textContent = hint;
            el.hint.hidden = false;
        }

        el.state.hidden = true;
        el.panel.hidden = false;
    }

    function showWebLink(tg, targetUrl) {
        var url = targetUrl || WEB_URL;
        el.openweb.hidden = false;
        el.openweb.addEventListener('click', function (e) {
            e.preventDefault();
            // openLink lets Telegram own the jump (external browser / its own webview, per client).
            // A bare href would navigate the Mini App's own frame away and strand the person.
            if (tg && tg.openLink) tg.openLink(url); else window.open(url, '_blank');
        });
    }

    // ── time ────────────────────────────────────────────────────────────────────────────────────
    //
    // #3058 landed: slot instants are true UTC now, so this renders in the DEVICE's timezone like any
    // honest client would. The previous version pinned timeZone: 'UTC' on every formatter — deliberately,
    // and correctly for its moment: storage held local wall-time labelled UTC, the web app read it back on
    // a UTC server, and the two errors cancelled. Rendering device-local then would have shown 22:00 for
    // the class the web app called 19:00, and the honest surface would have looked like the broken one.
    //
    // Both halves move together or neither does. That is why this pin could not be lifted on its own, and
    // why it is lifted HERE rather than in a tidy-up: the frame changed underneath it.
    var fmtTime = new Intl.DateTimeFormat('uk-UA', { hour: '2-digit', minute: '2-digit' });
    var fmtDate = new Intl.DateTimeFormat('uk-UA', { weekday: 'short', day: 'numeric', month: 'short' });

    function localDayIndex(date) {
        // Day bucket in the SAME frame the times are rendered in — mixing frames is what puts "завтра" on
        // a row showing today's date. It moved from UTC to device-local with the formatters above, for
        // exactly the reason the old comment gave for keeping them together.
        return Math.floor((date.getTime() - date.getTimezoneOffset() * 60000) / 86400000);
    }

    function describeWhen(startIso, endIso) {
        var start = new Date(startIso);
        var end = new Date(endIso);
        if (isNaN(start.getTime())) return '';

        var days = localDayIndex(start) - localDayIndex(new Date());
        var day = days === 0 ? 'сьогодні' : days === 1 ? 'завтра' : fmtDate.format(start);
        var time = fmtTime.format(start) + (isNaN(end.getTime()) ? '' : ' – ' + fmtTime.format(end));

        return day + ', ' + time;
    }

    // ── rendering ───────────────────────────────────────────────────────────────────────────────

    function clearRows() {
        while (el.rows.firstChild) el.rows.removeChild(el.rows.firstChild);
    }

    function appendRow(titleText, whenText, isSkeleton) {
        var row = document.createElement('div');
        row.className = 'ma-row';

        var t = document.createElement('div');
        var w = document.createElement('div');

        if (isSkeleton) {
            // Skeleton reserves the EXACT dimensions of a real row, so the swap causes zero shift.
            t.className = 'ma-sk ma-sk--t';
            w.className = 'ma-sk ma-sk--w';
        } else {
            t.className = 'ma-row-t';
            w.className = 'ma-row-w';
            t.textContent = titleText;
            w.textContent = whenText;
        }

        row.appendChild(t);
        row.appendChild(w);
        el.rows.appendChild(row);
    }

    function showSkeleton() {
        clearRows();
        for (var i = 0; i < SKELETON_ROWS; i++) appendRow(null, null, true);
    }

    function renderRows(items) {
        clearRows();
        items.forEach(function (c) {
            appendRow(c.title, describeWhen(c.startUtc, c.endUtc), false);
        });
    }

    function openListPanel(name) {
        el.state.hidden = true;
        el.list.hidden = false;
        el.greeting.textContent = 'Вітаємо, ' + (name || 'вас');
        el.root.classList.add('ma--top');   // a list grows down; it must not be vertically centred
    }

    function setListMessage(title, body) {
        el.listmsgT.textContent = title || '';
        el.listmsgB.textContent = body || '';
        el.listmsg.hidden = !title;

        // A panel with no rows is a single message again, so it centres like the other message
        // states. Only an actual LIST needs top-alignment. Rendering an empty state pinned to the
        // top of a phone leaves a screen of dead space under one sentence.
        el.root.classList.toggle('ma--top', el.rows.childElementCount > 0);
    }

    // ── data ────────────────────────────────────────────────────────────────────────────────────

    function loadCommitments(token, hasDataAlready) {
        var skeletonTimer = null;

        if (!hasDataAlready) {
            skeletonTimer = setTimeout(showSkeleton, SKELETON_DELAY_MS);
        }

        setListMessage(null, null);
        el.retry.hidden = true;

        return fetch('/api/telegram/miniapp/me/commitments', {
            headers: { 'Authorization': 'Bearer ' + token }
        }).then(function (response) {
            if (!response.ok) throw new Error('http ' + response.status);
            return response.json();
        }).then(function (items) {
            if (skeletonTimer) clearTimeout(skeletonTimer);
            el.stale.hidden = true;

            if (!items || !items.length) {
                clearRows();
                setListMessage(TEXT.empty.title, TEXT.empty.body);
                return;
            }

            renderRows(items);
            setListMessage(null, null);   // also restores top-alignment now that rows exist
        }).catch(function () {
            if (skeletonTimer) clearTimeout(skeletonTimer);

            if (hasDataAlready) {
                // Never blank out data someone is reading because a refresh failed. Mark it stale
                // and leave it on screen — a list that vanishes is worse than a list that is old.
                el.stale.textContent = TEXT.stale;
                el.stale.hidden = false;
            } else {
                clearRows();
                setListMessage(TEXT.listError.title, TEXT.listError.body);
            }

            el.retry.hidden = false;
        });
    }

    // #4513 — requestContact() shares the phone number with the BOT, server-side, never back to this
    // JS (Telegram's own platform docs: "The phone number itself does not return to the JavaScript
    // callback. It only comes back to the bot as a server-side update"). So a share only tells us
    // WHETHER the person agreed — the match itself happens in TelegramContactSharedHandler, off a
    // separate webhook delivery, and the only way this screen can learn the outcome is to ask /auth
    // again. `status` is Telegram's own field name for the callback payload.
    var CONTACT_POLL_ATTEMPTS = 3;
    var CONTACT_POLL_DELAY_MS = 1500;

    function authenticate(tenantId, tg) {
        return fetch('/api/telegram/miniapp/auth', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', 'X-Tenant-Id': tenantId },
            body: JSON.stringify({ initData: tg.initData })
        }).then(function (response) {
            if (!response.ok) return null;
            return response.json();
        });
    }

    function delay(ms) {
        return new Promise(function (resolve) { setTimeout(resolve, ms); });
    }

    function requestContactShare(tg) {
        return new Promise(function (resolve) {
            if (!tg.requestContact) { resolve(false); return; }
            tg.requestContact(function (result) {
                resolve(!!result && result.status === 'sent');
            });
        });
    }

    // A match is usually fast, but this screen cannot observe it directly — an ambiguous match, no
    // match, or a genuinely slow webhook all look identical from here (still not linked). Giving up
    // after a few tries and falling back to the web handoff is the honest answer to "I don't know",
    // not a claim that any particular one of those happened.
    function pollAfterContactShare(tenantId, tg, attemptsLeft) {
        return authenticate(tenantId, tg).then(function (result) {
            if ((result && result.isLinked) || attemptsLeft <= 1) return result;
            return delay(CONTACT_POLL_DELAY_MS).then(function () {
                return pollAfterContactShare(tenantId, tg, attemptsLeft - 1);
            });
        });
    }

    function showNotLinked(tg) {
        showMessage(TEXT.notLinked.title, TEXT.notLinked.body, TEXT.notLinked.hint);
        showWebLink(tg, NOTIFICATIONS_SETTINGS_URL);
    }

    function showLinkedList(result, tg) {
        // The token stays in this closure for the screen's lifetime and is never persisted:
        // storing a bearer token in a webview's localStorage buys nothing and costs a liability.
        var name = (tg.initDataUnsafe && tg.initDataUnsafe.user && tg.initDataUnsafe.user.first_name) || '';
        openListPanel(name);
        showWebLink(tg);

        var loaded = false;
        el.retry.addEventListener('click', function () {
            loadCommitments(result.token, loaded);
        });

        loadCommitments(result.token, false).then(function () {
            loaded = el.rows.childElementCount > 0;
        });
    }

    function main() {
        var tg = window.Telegram && window.Telegram.WebApp;

        if (!tg || !tg.initData) {
            showMessage(TEXT.outsideTelegram.title, TEXT.outsideTelegram.body);
            return;
        }

        tg.ready();
        tg.expand();
        applyTelegramTheme(tg);

        var tenantId = tenantIdFromUrl();
        if (!tenantId) {
            showMessage(TEXT.misconfigured.title, TEXT.misconfigured.body);
            return;
        }

        authenticate(tenantId, tg).then(function (result) {
            if (!result) {
                showMessage(TEXT.authFailed.title, TEXT.authFailed.body);
                return;
            }

            if (!result.isLinked) {
                // Order of preference (#4501, owner decision): requestContact first — no round trip out
                // of Telegram at all — the web handoff only once that has nothing more to offer.
                return requestContactShare(tg).then(function (shared) {
                    if (!shared) {
                        showNotLinked(tg);
                        return;
                    }

                    return pollAfterContactShare(tenantId, tg, CONTACT_POLL_ATTEMPTS).then(function (retried) {
                        if (retried && retried.isLinked) {
                            showLinkedList(retried, tg);
                        } else {
                            showNotLinked(tg);
                        }
                    });
                });
            }

            showLinkedList(result, tg);
        }).catch(function () {
            showMessage(TEXT.authFailed.title, TEXT.authFailed.body);
        });
    }

    // Telegram hands the host page its own palette. Mirroring it is what makes a Mini App look like part
    // of the client rather than a website in a box. Written through the CSSOM rather than as a style="…"
    // attribute in the markup: this route's CSP is `style-src 'self'` with no 'unsafe-inline', which
    // rejects style attributes and <style> blocks in the document but does not police CSSOM writes.
    function applyTelegramTheme(tg) {
        var params = tg.themeParams || {};
        var map = {
            '--tg-bg': params.bg_color,
            '--tg-text': params.text_color,
            '--tg-hint': params.hint_color,
            '--tg-link': params.link_color,
            '--tg-section-bg': params.secondary_bg_color
        };

        Object.keys(map).forEach(function (name) {
            if (map[name]) document.documentElement.style.setProperty(name, map[name]);
        });
    }

    function tenantIdFromUrl() {
        // The tenant rides in the Web App URL the studio's bot is configured with (…/telegram-miniapp/?t=<guid>).
        // It is NOT a trust boundary: the server validates initData's HMAC against THAT tenant's bot token,
        // so naming another tenant simply fails the signature check. It only says which bot is asking.
        var value = new URLSearchParams(window.location.search).get('t');
        return value && /^[0-9a-f-]{36}$/i.test(value) ? value : null;
    }

    main();
})();
