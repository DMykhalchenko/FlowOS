// SPDX-License-Identifier: Apache-2.0
// offline.html — the page the service worker serves when a navigation finds no network (#7543, DEC-299). It is a static file with no request pipeline and the app's CSP is
// `script-src 'self'`, so its behaviour lives here, not in an inline script (an inline one is refused by the browser and never runs).
//
// #11319 / ADR-0031 (board OfflineSnapshot, D52-X19): when the person switched «Зберігати розклад на цьому пристрої» on, the page also draws «Ваш розклад · Збережено <коли>» — the
// snapshot that /js/offline-snapshot.js reads. No snapshot, an expired one or one of another person (read() answers null) leaves the page exactly as it was: there is no
// empty state of its own and nothing here is an error.
(function (root) {
    'use strict';

    var TEXT = {
        uk: {
            title: 'Ваш розклад', note: 'Розклад збережено на цьому пристрої. Вимкнути — «Меню → Моє → Безпека».',
            saved: 'Збережено', today: 'Сьогодні', tomorrow: 'Завтра', yesterday: 'вчора', todayLower: 'сьогодні', online: 'онлайн', booked: 'записано',
            weekdaysShort: ['нд', 'пн', 'вт', 'ср', 'чт', 'пт', 'сб'],
            weekdaysLong: ['Неділя', 'Понеділок', 'Вівторок', 'Середа', 'Четвер', 'Пʼятниця', 'Субота'],
            months: ['січня', 'лютого', 'березня', 'квітня', 'травня', 'червня', 'липня', 'серпня', 'вересня', 'жовтня', 'листопада', 'грудня']
        },
        en: {
            title: 'Your schedule', note: 'The schedule is stored on this device. Switch it off in Menu → My → Security.',
            saved: 'Saved', today: 'Today', tomorrow: 'Tomorrow', yesterday: 'yesterday', todayLower: 'today', online: 'online', booked: 'booked',
            weekdaysShort: ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'],
            weekdaysLong: ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'],
            months: ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December']
        }
    };

    function two(n) { return (n < 10 ? '0' : '') + n; }
    function clock(d) { return two(d.getHours()) + ':' + two(d.getMinutes()); }
    function dayStart(d) { return new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime(); }
    function dayDiff(d, now) { return Math.round((dayStart(d) - dayStart(now)) / 86400000); }

    // A pure function of the snapshot, the time and the language: what the block says. The times are the device's own (a page with no network cannot know the studio's zone).
    function buildModel(snapshot, nowMs, lang) {
        var t = TEXT[lang] || TEXT.uk;
        var now = new Date(nowMs);
        var entries = snapshot && Array.isArray(snapshot.entries) ? snapshot.entries : [];
        var groups = [];
        entries.forEach(function (e) {
            var start = new Date(e.startUtc);
            if (isNaN(start.getTime()) || start.getTime() < nowMs) return;
            var diff = dayDiff(start, now);
            var key = dayStart(start);
            var group = groups.length && groups[groups.length - 1].key === key ? groups[groups.length - 1] : null;
            if (!group) {
                var date = start.getDate() + ' ' + t.months[start.getMonth()];
                var short = t.weekdaysShort[start.getDay()] + ', ' + date;
                group = {
                    key: key,
                    label: diff === 0 ? t.today : diff === 1 ? t.tomorrow : t.weekdaysLong[start.getDay()],
                    date: diff === 0 || diff === 1 ? short : date,
                    rows: []
                };
                groups.push(group);
            }
            var where = e.format === 'online' ? t.online : e.place;
            group.rows.push({
                time: clock(start),
                title: e.title || '',
                sub: [e.organizer, where].filter(function (x) { return !!x; }).join(' · '),
                status: e.status === 'Confirmed' ? t.booked : ''
            });
        });

        var written = snapshot && typeof snapshot.writtenAt === 'number' ? new Date(snapshot.writtenAt) : new Date(NaN);
        var back = isNaN(written.getTime()) ? 0 : dayDiff(written, now);
        var when = isNaN(written.getTime()) ? '' : t.saved + ' ' + (back === 0 ? t.todayLower + ', ' + clock(written)
            : back === -1 ? t.yesterday + ', ' + clock(written)
            : written.getDate() + ' ' + t.months[written.getMonth()] + ', ' + clock(written));
        return { title: t.title, note: t.note, when: when, groups: groups };
    }

    // The app draws the same block in its own page (#14130), so it takes the words from here: null when there is nothing to show.
    function saved(language) {
        if (!root.flowosOfflineSnapshot) return Promise.resolve(null);
        return root.flowosOfflineSnapshot.read().then(function (snapshot) {
            var model = buildModel(snapshot, Date.now(), language);
            return model.groups.length === 0 ? null : model;
        });
    }

    root.flowosOfflinePage = { buildModel: buildModel, saved: saved };
    // Everything below is the page offline.html itself; the app loads this file for its words only.
    if (!root.document || !root.document.querySelector('.offline-card')) return;

    var doc = root.document;
    var lang = 'uk';
    // No IStringLocalizer here — mirrors the CookieRequestCultureProvider FlowOS.Web already sets (LocalizationExtensions.cs), Ukrainian-default per #2909.
    if (/(?:^|;\s*)\.AspNetCore\.Culture=[^;]*c%3Den/.test(doc.cookie)) {
        lang = 'en';
        doc.documentElement.lang = 'en';
        doc.querySelector('[data-i18n=title]').textContent = 'No internet';
        doc.querySelector('[data-i18n=message]').textContent =
            'This page opens by itself as soon as the connection is back. Your bookings and payments are not lost.';
        doc.querySelector('[data-i18n=retry]').textContent = 'Retry';
    }

    // It opens by itself: the browser says when the network is back, and the page the visitor was on is asked for again. No timer, nothing stored.
    window.addEventListener('online', function () { location.reload(); });

    var retry = doc.querySelector('[data-i18n=retry]');
    if (retry) retry.addEventListener('click', function () { location.reload(); });

    function el(tag, className, text) {
        var node = doc.createElement(tag);
        if (className) node.className = className;
        if (text !== undefined) node.textContent = text;
        return node;
    }

    function draw(snapshot) {
        var model = buildModel(snapshot, Date.now(), lang);
        var section = doc.querySelector('[data-snapshot]');
        if (!section || model.groups.length === 0) return;

        section.querySelector('[data-snapshot-title]').textContent = model.title;
        section.querySelector('[data-snapshot-when]').textContent = model.when;
        section.querySelector('[data-snapshot-note]').textContent = model.note;
        var list = section.querySelector('[data-snapshot-list]');
        model.groups.forEach(function (group) {
            var head = el('div', 'os-day');
            head.appendChild(el('span', 'os-day-name', group.label));
            head.appendChild(el('span', 'os-day-date', group.date));
            list.appendChild(head);
            group.rows.forEach(function (row) {
                var line = el('div', 'os-row');
                line.appendChild(el('span', 'os-time', row.time));
                var what = el('span', 'os-what');
                what.appendChild(el('span', 'os-title', row.title));
                if (row.sub) what.appendChild(el('span', 'os-sub', row.sub));
                line.appendChild(what);
                if (row.status) line.appendChild(el('span', 'os-status', row.status));
                list.appendChild(line);
            });
        });
        section.hidden = false;
        var card = doc.querySelector('.offline-card');
        if (card) card.classList.add('offline-card--wide');
    }

    // Any failure — no IndexedDB, a private window, a blocked database — leaves the page as it is.
    try {
        if (root.flowosOfflineSnapshot) root.flowosOfflineSnapshot.read().then(draw).catch(function () {});
    } catch {
        // the page stays as it was
    }
})(typeof window !== 'undefined' ? window : globalThis);
