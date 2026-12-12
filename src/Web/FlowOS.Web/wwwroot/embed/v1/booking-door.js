// SPDX-License-Identifier: Apache-2.0
// FlowOS booking widget loader — v1 (ADR-0024). A studio pastes:
//
//   <script async src="https://<flowos>/embed/v1/booking-door.js"></script>
//   <booking-door studio="<slug>"></booking-door>
//
// This file is the ONLY FlowOS code that runs in the studio's own page, so it does as little as it can:
// it draws one trigger button, and on click opens a full-viewport, transparent <iframe> to the framed
// FlowOS page (/embed/s/<slug>). It never fetches data and never draws booking UI. The frame — and the
// live connection behind it — exists only while the widget is open.
//
// Contract (stable within v1): the `studio`, `lang` and `theme` attributes, and (#7636, DEC-342) the optional `hall`,
// `teacher` and `discipline` that narrow the panel to them and `variant` (`fill` | `outline`) for the look of the button;
// the element's own text as the
// button label; the DOM events `flowos:widget_open`, `flowos:service_selected`, `flowos:booking_complete`
// and `flowos:close` dispatched on the element (bubbling), none of which carries personal data.
(function () {
    'use strict';

    if (window.customElements.get('booking-door')) return;

    // The origin this script was served from is the only origin the loader ever talks to or listens to.
    var ORIGIN = new URL(document.currentScript.src).origin;
    var SOURCE = 'flowos-booking-door';
    var READY_TIMEOUT_MS = 12000;
    var LABELS = {
        uk: { trigger: 'Записатись', frame: 'Запис', down: 'Сервіс тимчасово недоступний', close: 'Закрити' },
        en: { trigger: 'Book a class', frame: 'Booking', down: 'Service temporarily unavailable', close: 'Close' }
    };

    // Each studio's door config arrives as a tiny script (no CORS needed) that calls this with the slug.
    // Prototype-less maps: the key is a slug the PAGE supplies, and `constructor` is a valid one.
    var waiting = Object.create(null);
    var configs = Object.create(null);
    window.__flowosBookingDoor = function (slug, config) {
        configs[slug] = config;
        (waiting[slug] || []).forEach(function (resolve) { resolve(config); });
        delete waiting[slug];
    };

    function loadConfig(slug) {
        if (configs[slug]) return Promise.resolve(configs[slug]);
        return new Promise(function (resolve) {
            var first = !waiting[slug];
            (waiting[slug] = waiting[slug] || []).push(resolve);
            if (!first) return;
            var script = document.createElement('script');
            script.async = true;
            script.src = ORIGIN + '/embed/v1/door.js?studio=' + encodeURIComponent(slug);
            // A failed load is "no widget": the element stays empty and the page is untouched.
            script.onerror = function () { window.__flowosBookingDoor(slug, { available: false }); };
            document.head.appendChild(script);
        });
    }

    function language(element) {
        var own = (element.getAttribute('lang') || '').toLowerCase();
        var page = (document.documentElement.lang || '').toLowerCase().slice(0, 2);
        return LABELS[own] ? own : (LABELS[page] ? page : 'uk');
    }

    function theme(element) {
        var own = element.getAttribute('theme');
        if (own === 'light' || own === 'dark') return own;
        return window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
    }

    // The values a studio may pin the panel to, passed on as they are to /embed/s/<slug>, which narrows the read and answers a value
    // it does not know with an empty list. Trimmed and cut, never judged here: a discipline is «Aerial Yoga», and a hall may be in Cyrillic.
    // URLSearchParams encodes it, so an attribute the page supplies cannot become more than one query value.
    var FILTERS = ['hall', 'teacher', 'discipline'];

    function filterValue(element, name) {
        return (element.getAttribute(name) || '').trim().slice(0, 64);
    }

    // `outline` draws the label and a border in the space colour on the page's own background; anything else is the fill.
    function variant(element) {
        return element.getAttribute('variant') === 'outline' ? 'outline' : 'fill';
    }

    // Styles are set through the CSSOM, never as markup: a studio's own Content-Security-Policy may forbid
    // inline <style> and style="" on its page, and the widget must not need that page relaxed.
    function style(node, declarations) {
        Object.keys(declarations).forEach(function (name) { node.style.setProperty(name, declarations[name]); });
        return node;
    }

    function BookingDoor() { return Reflect.construct(HTMLElement, [], BookingDoor); }
    BookingDoor.prototype = Object.create(HTMLElement.prototype);
    BookingDoor.prototype.constructor = BookingDoor;
    Object.setPrototypeOf(BookingDoor, HTMLElement);

    BookingDoor.prototype.connectedCallback = function () {
        var self = this;
        var slug = (this.getAttribute('studio') || '').trim().toLowerCase();
        if (!slug || this._trigger) return;

        if (!this._root) {
            // The studio's own label, read once, before the shadow root hides the element's children.
            this._ownLabel = (this.textContent || '').trim();
            this._root = this.attachShadow({ mode: 'open' });
        }

        // Asked on EVERY connect until the trigger exists: a page framework may detach the element before
        // the answer arrives and attach it again later, and that must not leave the door empty for good.
        loadConfig(slug).then(function (config) {
            if (!config || !config.available || !self.isConnected || self._trigger) return;
            self._slug = slug;
            self._config = config;
            self._renderTrigger(self._ownLabel || LABELS[language(self)].trigger);
        });
    };

    BookingDoor.prototype.disconnectedCallback = function () { this._close(false); };

    BookingDoor.prototype._renderTrigger = function (label) {
        var self = this;
        var outline = variant(this) === 'outline';
        var button = document.createElement('button');
        button.type = 'button';
        button.textContent = label;
        style(button, {
            'display': 'inline-flex', 'align-items': 'center', 'min-height': '48px', 'padding': '12px 20px',
            'border': outline ? '2px solid ' + this._config.fill : '0', 'border-radius': '8px',
            'background': outline ? 'transparent' : this._config.fill, 'color': outline ? this._config.fill : this._config.ink,
            'font': 'inherit', 'font-weight': '500', 'line-height': '1.2', 'cursor': 'pointer',
            '-webkit-tap-highlight-color': 'transparent'
        });
        // Visible on any background the studio's page may have: an outline in the label ink, haloed by the fill.
        button.addEventListener('focus', function () {
            if (button.matches(':focus-visible'))
                style(button, { 'outline': '2px solid ' + self._config.ink, 'outline-offset': '2px', 'box-shadow': '0 0 0 4px ' + self._config.fill });
        });
        button.addEventListener('blur', function () { style(button, { 'outline': 'none', 'box-shadow': 'none' }); });
        button.addEventListener('pointerdown', function () { style(button, { 'transform': 'translateY(1px)' }); });
        ['pointerup', 'pointerleave', 'pointercancel'].forEach(function (name) {
            button.addEventListener(name, function () { style(button, { 'transform': 'none' }); });
        });
        button.addEventListener('click', function () { self.open(); });
        this._root.appendChild(button);
        this._trigger = button;
    };

    BookingDoor.prototype.open = function () {
        var self = this;
        if (this._frame || !this._config) return;

        var params = new URLSearchParams({ lang: language(this), theme: theme(this), host: window.location.origin });
        // The visitor's zone, so an online class can also be shown on their own clock. A browser that cannot
        // name one sends none, and the frame shows the studio's clock alone.
        var zone = window.Intl && Intl.DateTimeFormat().resolvedOptions().timeZone;
        if (zone) params.set('tz', zone);
        FILTERS.forEach(function (name) {
            var value = filterValue(self, name);
            if (value) params.set(name, value);
        });
        // Campaign parameters of the page the visitor arrived on travel with the frame; nothing else of the URL does.
        new URLSearchParams(window.location.search).forEach(function (value, name) {
            if (/^utm_[a-z_]{1,24}$/.test(name)) params.set(name, value.slice(0, 120));
        });

        var frame = document.createElement('iframe');
        frame.title = LABELS[language(this)].frame;
        frame.src = ORIGIN + '/embed/s/' + encodeURIComponent(this._slug) + '?' + params.toString();
        frame.setAttribute('allowtransparency', 'true');
        style(frame, {
            'position': 'fixed', 'inset': '0', 'width': '100%', 'height': '100%', 'border': '0', 'margin': '0',
            'background': 'transparent', 'z-index': '2147483646',
            // A frame whose colour scheme differs from its embedder's gets an opaque canvas from the browser;
            // the framed page declares `light` too, so the studio's page shows through in both themes.
            'color-scheme': 'light'
        });

        this._onMessage = function (event) {
            // Only FlowOS's own origin, and only THIS frame's window, may speak to the page.
            if (event.origin !== ORIGIN || event.source !== frame.contentWindow) return;
            var data = event.data;
            if (!data || data.source !== SOURCE) return;
            if (data.type === 'ready') { self._ready = true; clearTimeout(self._readyTimer); }
            else if (data.type === 'close') self._close(true);
            else if (data.type === 'event' && /^(widget_open|service_selected|booking_complete)$/.test(data.name))
                self.dispatchEvent(new CustomEvent('flowos:' + data.name, { bubbles: true, composed: true, detail: data.detail || {} }));
        };
        this._onKey = function (event) { if (event.key === 'Escape') self._close(true); };
        window.addEventListener('message', this._onMessage);
        document.addEventListener('keydown', this._onKey);

        // The page behind must not scroll under the sheet; the previous value is put back on close.
        this._overflow = document.documentElement.style.overflow;
        document.documentElement.style.overflow = 'hidden';

        this._ready = false;
        this._frame = frame;
        document.body.appendChild(frame);
        frame.focus();

        // A frame the browser refused, or a server that is down, never says "ready" — and never fires an
        // error the page could hear. After the wait the visitor is told, and the page is given back.
        this._readyTimer = setTimeout(function () { if (!self._ready) self._showDown(); }, READY_TIMEOUT_MS);
    };

    BookingDoor.prototype._showDown = function () {
        var self = this;
        var labels = LABELS[language(this)];
        this._close(false);

        var scrim = style(document.createElement('div'), {
            'position': 'fixed', 'inset': '0', 'z-index': '2147483646', 'display': 'flex', 'align-items': 'center',
            'justify-content': 'center', 'padding': '16px', 'background': 'rgba(24,23,18,.46)'
        });
        var panel = style(document.createElement('div'), {
            'max-width': '360px', 'padding': '24px 20px', 'border-radius': '18px', 'background': '#e8ddc8',
            'color': '#2a2620', 'font': '16px/1.4 system-ui, sans-serif', 'text-align': 'center'
        });
        panel.setAttribute('role', 'alertdialog');
        panel.setAttribute('aria-label', labels.down);
        panel.appendChild(document.createTextNode(labels.down));
        var close = style(document.createElement('button'), {
            'display': 'block', 'min-height': '44px', 'margin': '12px auto 0', 'padding': '0 16px', 'border': '0',
            'background': 'none', 'color': '#495e30', 'font': 'inherit', 'cursor': 'pointer'
        });
        close.type = 'button';
        close.textContent = labels.close;
        panel.appendChild(close);
        scrim.appendChild(panel);

        var dismiss = function () { scrim.remove(); if (self._trigger) self._trigger.focus(); };
        close.addEventListener('click', dismiss);
        scrim.addEventListener('click', function (event) { if (event.target === scrim) dismiss(); });
        this._root.appendChild(scrim);
        close.focus();
    };

    BookingDoor.prototype._close = function (announce) {
        if (!this._frame) return;
        clearTimeout(this._readyTimer);
        window.removeEventListener('message', this._onMessage);
        document.removeEventListener('keydown', this._onKey);
        document.documentElement.style.overflow = this._overflow || '';
        this._frame.remove();
        this._frame = null;
        if (announce) {
            if (this._trigger) this._trigger.focus();
            this.dispatchEvent(new CustomEvent('flowos:close', { bubbles: true, composed: true }));
        }
    };

    window.customElements.define('booking-door', BookingDoor);
})();
