// FlowOS Telegram Mini App — slice 1 (#2971).
//
// What this screen is FOR: the backend auth endpoint existed, was mapped, and had no caller. This is
// the caller. It authenticates the person Telegram already knows, and then tells them the truth about
// where they stand — which today is almost always «not linked», because a Mini-App token carries no
// PlatformActorId and no endpoint accepts it, so there is nothing else it could honestly show yet.
//
// Deliberately NOT here (tracked separately, see the issue): reading «Актуальне». That needs the bound
// ActorId inside the token and at least one read endpoint opted into the JWT bearer scheme. Drawing a
// bookings list before those exist would build a second unreachable surface on top of the first.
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
        linked: {
            title: 'Вітаємо, ',
            body: 'Цей Telegram підключено до вашого профілю FlowOS. Сюди приходитимуть нагадування ' +
                  'про заняття та підтвердження записів.',
            hint: 'Розклад і записи поки що живуть у застосунку FlowOS — цей екран їх ще не показує.'
        },
        notLinked: {
            title: 'Цей Telegram ще не підключено',
            body: 'Ми не знаємо, кому з FlowOS належить цей Telegram, тож поки не можемо показати ваші ' +
                  'записи. Підключення робиться один раз і займає хвилину.',
            hint: 'Відкрийте FlowOS у браузері → Налаштування → Сповіщення → «Підключити Telegram». ' +
                  'Там зʼявиться кнопка, яка поверне вас у цей чат і завершить підключення.'
        }
    };

    var stateEl = document.getElementById('state');
    var panelEl = document.getElementById('panel');
    var titleEl = document.getElementById('title');
    var bodyEl = document.getElementById('body');
    var hintEl = document.getElementById('hint');

    function show(title, body, hint) {
        titleEl.textContent = title;
        bodyEl.textContent = body;

        if (hint) {
            hintEl.textContent = hint;
            hintEl.hidden = false;
        }

        stateEl.hidden = true;
        panelEl.hidden = false;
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

    function main() {
        var tg = window.Telegram && window.Telegram.WebApp;

        if (!tg || !tg.initData) {
            show(TEXT.outsideTelegram.title, TEXT.outsideTelegram.body);
            return;
        }

        tg.ready();
        tg.expand();
        applyTelegramTheme(tg);

        var tenantId = tenantIdFromUrl();
        if (!tenantId) {
            show(TEXT.misconfigured.title, TEXT.misconfigured.body);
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
                show(TEXT.authFailed.title, TEXT.authFailed.body);
                return;
            }

            // The token is held only for this screen's lifetime. It is deliberately NOT persisted:
            // nothing accepts it yet, and storing a bearer token in a webview's localStorage to be
            // used by nobody is a liability with no benefit.
            if (result.isLinked) {
                var name = (tg.initDataUnsafe && tg.initDataUnsafe.user && tg.initDataUnsafe.user.first_name) || '';
                show(TEXT.linked.title + (name || 'вас') + '!', TEXT.linked.body, TEXT.linked.hint);
                return;
            }

            show(TEXT.notLinked.title, TEXT.notLinked.body, TEXT.notLinked.hint);
        }).catch(function () {
            show(TEXT.authFailed.title, TEXT.authFailed.body);
        });
    }

    main();
})();
