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
            hint: 'Відкрийте FlowOS у браузері → Налаштування → Сповіщення → «Підключити Telegram». ' +
                  'Там зʼявиться кнопка, яка поверне вас у цей чат і завершить підключення.'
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

    function showWebLink(tg) {
        el.openweb.hidden = false;
        el.openweb.addEventListener('click', function (e) {
            e.preventDefault();
            // openLink lets Telegram own the jump (external browser / its own webview, per client).
            // A bare href would navigate the Mini App's own frame away and strand the person.
            if (tg && tg.openLink) tg.openLink(WEB_URL); else window.open(WEB_URL, '_blank');
        });
    }

    // ── time ────────────────────────────────────────────────────────────────────────────────────
    //
    // DELIBERATE, AND THE OPPOSITE OF WHAT LOOKS RIGHT: every formatter below pins timeZone: 'UTC',
    // so the stored clock value is rendered VERBATIM rather than converted to the device's timezone.
    //
    // Why: slot times are currently written as local wall-time labelled UTC and read back on a
    // UTC-TZ server, so the two errors cancel and the web app shows the hour the studio typed
    // (#3058). A device-local render here would be the only honest one in the product — and would
    // therefore show 22:00 for the class the web app calls 19:00, making the correct surface look
    // broken. Owner decision (2026-07-19): one consistent answer beats two disagreeing ones.
    //
    // DO NOT "fix" this to toLocaleTimeString() without #3058. It reads like an obvious improvement
    // and silently breaks the agreement between two surfaces. When #3058 lands, drop every
    // timeZone: 'UTC' below and delete this comment.
    var fmtTime = new Intl.DateTimeFormat('uk-UA', { timeZone: 'UTC', hour: '2-digit', minute: '2-digit' });
    var fmtDate = new Intl.DateTimeFormat('uk-UA', { timeZone: 'UTC', weekday: 'short', day: 'numeric', month: 'short' });

    function utcDayIndex(date) {
        // Day bucket in the SAME frame the times are rendered in — mixing frames here is what puts
        // "завтра" on a row that says today's date.
        return Math.floor(Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate()) / 86400000);
    }

    function describeWhen(startIso, endIso) {
        var start = new Date(startIso);
        var end = new Date(endIso);
        if (isNaN(start.getTime())) return '';

        var days = utcDayIndex(start) - utcDayIndex(new Date());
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

        fetch('/api/telegram/miniapp/auth', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', 'X-Tenant-Id': tenantId },
            body: JSON.stringify({ initData: tg.initData })
        }).then(function (response) {
            if (!response.ok) return null;
            return response.json();
        }).then(function (result) {
            if (!result) {
                showMessage(TEXT.authFailed.title, TEXT.authFailed.body);
                return;
            }

            if (!result.isLinked) {
                showMessage(TEXT.notLinked.title, TEXT.notLinked.body, TEXT.notLinked.hint);
                showWebLink(tg);
                return;
            }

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
