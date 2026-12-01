// SPDX-License-Identifier: Apache-2.0
// D52-K12 (owner 07.11; default «м’який пузирёк», 08.11): the quiet «pop» of a key. Synthesised in Web Audio — a sine 260 → 110 Hz over 35 ms with a fast decay, about −24 dB from full — so there is no file to load.
// It plays on RELEASE (pointerup), never on hover, never for a disabled key, and not more often than once per 60 ms; a phone also gets navigator.vibrate(8) where there is one. The setting is the attribute
// data-press-sound="off" on <html> (the server writes it from the account — App.razor; absent or "on" = on) and is changed through flowosPressSound.set, which also tells the server.
var FLOWOS_PRESS_GATE_MS = 60;
// D52-X31: what clicks is whatever the stylesheet marks with --flow-press: 1 (app.css); a pressed child of a mark counts, so the search climbs a few levels.
var FLOWOS_PRESS_CLIMB = 6;
var flowosPressContext = null;
var flowosPressLastAt = -FLOWOS_PRESS_GATE_MS;

function flowosPressSoundIsOn() {
    return document.documentElement.getAttribute('data-press-sound') !== 'off';
}

// Created on the first touch of the page (a gesture), so the first pop is not late.
function flowosPressMarked(node) {
    for (var el = node, i = 0; el && el.nodeType === 1 && i < FLOWOS_PRESS_CLIMB; el = el.parentElement, i++) {
        if (getComputedStyle(el).getPropertyValue('--flow-press').trim() === '1') return el;
    }
    return null;
}

function flowosPressContextGet() {
    if (flowosPressContext === null) {
        var Ctor = window.AudioContext || window.webkitAudioContext;
        if (!Ctor) return null;
        flowosPressContext = new Ctor();
    }
    if (flowosPressContext.state === 'suspended') flowosPressContext.resume();
    return flowosPressContext;
}

function flowosPressPop() {
    var ctx = flowosPressContextGet();
    if (ctx === null) return;
    var t = ctx.currentTime;
    var osc = ctx.createOscillator();
    var gain = ctx.createGain();
    osc.type = 'sine';
    osc.frequency.setValueAtTime(260, t);
    osc.frequency.exponentialRampToValueAtTime(110, t + 0.035);
    gain.gain.setValueAtTime(0.063, t);
    gain.gain.exponentialRampToValueAtTime(0.0001, t + 0.035);
    osc.connect(gain);
    gain.connect(ctx.destination);
    osc.start(t);
    osc.stop(t + 0.04);
}

document.addEventListener('pointerdown', function () {
    if (flowosPressSoundIsOn()) flowosPressContextGet();
}, true);

document.addEventListener('pointerup', function (e) {
    if (!flowosPressSoundIsOn()) return;
    var target = flowosPressMarked(e.target);
    if (target === null || target.disabled || target.getAttribute('aria-disabled') === 'true') return;
    var now = performance.now();
    if (now - flowosPressLastAt < FLOWOS_PRESS_GATE_MS) return;
    flowosPressLastAt = now;
    flowosPressPop();
    if (e.pointerType === 'touch' && navigator.vibrate) navigator.vibrate(8);
}, true);

window.flowosPressSound = {
    isOn: flowosPressSoundIsOn,
    // Takes effect at once on this page; the server keeps it in the account so it follows the person.
    set: function (on) {
        document.documentElement.setAttribute('data-press-sound', on ? 'on' : 'off');
        return fetch('/ui/press-sound', {
            method: 'POST',
            credentials: 'same-origin',
            headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
            body: 'enabled=' + (on ? 'true' : 'false'),
        }).then(function (r) { return r.ok; }, function () { return false; });
    },
};
