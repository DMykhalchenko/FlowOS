// SPDX-License-Identifier: Apache-2.0
// D52-X32 (owner 24.11, chosen by ear): the four sounds of an event that arrives while FlowOS is open — «payment», «message», «booking», «attention». Synthesised in Web Audio like the key pop of
// press-sound.js (sine voices with an exponential decay), so there is no file to load. play() only PLAYS a named sound; notify() is what an event calls: not more often than once per 10 s (whatever the sound), and not into a hidden tab, where the push already sounds. Quiet hours and «the person is
// already on the event's screen» are decided by the page that knows them (EventSoundListener) before it calls notify(). The setting «Звук сповіщень» is the attribute data-notify-sound="off" on <html> (the server writes it from the account — App.razor; absent or "on" = on), changed through
// flowosSounds.set, which also tells the server. D22-R2 decides push only, never a sound. A push sounds as the system's own sound; the browser gives no other.
var FLOWOS_SOUND_PEAK = 0.18;
var FLOWOS_SOUND_ATTACK = 0.005;
var FLOWOS_SOUND_FLOOR = 0.0001;
var FLOWOS_SOUND_GAP_MS = 10000;

// A voice: from Hz (to Hz, when it glides), starting at seconds, lasting seconds, at this share of the peak.
var FLOWOS_SOUNDS = {
    payment: [
        { hz: 1318, at: 0, seconds: 0.9, level: 1 },
        { hz: 2637, at: 0, seconds: 0.5, level: 0.5 },
        { hz: 1760, at: 0.08, seconds: 0.8, level: 0.75 },
    ],
    message: [
        { hz: 660, to: 520, at: 0, seconds: 0.07, level: 1 },
        { hz: 660, to: 520, at: 0.19, seconds: 0.07, level: 0.6 },
    ],
    booking: [
        { hz: 523, at: 0, seconds: 0.22, level: 1 },
        { hz: 659, at: 0.13, seconds: 0.3, level: 1 },
    ],
    attention: [
        { hz: 784, at: 0, seconds: 0.22, level: 1.2 },
        { hz: 622, at: 0.16, seconds: 0.34, level: 1.2 },
    ],
};

var flowosSoundContext = null;
var flowosSoundLastAt = -FLOWOS_SOUND_GAP_MS;

function flowosSoundIsOn() {
    return document.documentElement.getAttribute('data-notify-sound') !== 'off';
}

// Created on the first touch of the page (a gesture, which iOS requires), so the first event sound is not silent.
function flowosSoundContextGet() {
    if (flowosSoundContext === null) {
        var Ctor = window.AudioContext || window.webkitAudioContext;
        if (!Ctor) return null;
        flowosSoundContext = new Ctor();
    }
    if (flowosSoundContext.state === 'suspended') flowosSoundContext.resume();
    return flowosSoundContext;
}

function flowosSoundVoice(ctx, voice, start) {
    var t = start + voice.at;
    var osc = ctx.createOscillator();
    var gain = ctx.createGain();
    var peak = FLOWOS_SOUND_PEAK * voice.level;
    osc.type = 'sine';
    osc.frequency.setValueAtTime(voice.hz, t);
    if (voice.to) osc.frequency.exponentialRampToValueAtTime(voice.to, t + voice.seconds);
    gain.gain.setValueAtTime(FLOWOS_SOUND_FLOOR, t);
    gain.gain.exponentialRampToValueAtTime(peak, t + FLOWOS_SOUND_ATTACK);
    gain.gain.exponentialRampToValueAtTime(FLOWOS_SOUND_FLOOR, t + voice.seconds);
    osc.connect(gain);
    gain.connect(ctx.destination);
    osc.start(t);
    osc.stop(t + voice.seconds + 0.02);
}

document.addEventListener('pointerdown', function () {
    if (flowosSoundIsOn()) flowosSoundContextGet();
}, true);

window.flowosSounds = {
    isOn: flowosSoundIsOn,
    names: Object.keys(FLOWOS_SOUNDS),
    // True when it played; false when the setting is off, the name is unknown, or the browser has no audio.
    play: function (name) {
        var voices = FLOWOS_SOUNDS[name];
        if (!voices || !flowosSoundIsOn()) return false;
        var ctx = flowosSoundContextGet();
        if (ctx === null) return false;
        for (var i = 0; i < voices.length; i++) flowosSoundVoice(ctx, voices[i], ctx.currentTime);
        return true;
    },
    // An event arrived: play its sound unless one played in the last 10 s or the tab is hidden. True when it played.
    notify: function (name) {
        if (document.visibilityState === 'hidden') return false;
        var now = performance.now();
        if (now - flowosSoundLastAt < FLOWOS_SOUND_GAP_MS) return false;
        if (!window.flowosSounds.play(name)) return false;
        flowosSoundLastAt = now;
        return true;
    },
    // Takes effect at once on this page; the server keeps it in the account so it follows the person.
    set: function (on) {
        document.documentElement.setAttribute('data-notify-sound', on ? 'on' : 'off');
        return fetch('/ui/notify-sound', {
            method: 'POST',
            credentials: 'same-origin',
            headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
            body: 'enabled=' + (on ? 'true' : 'false'),
        }).then(function (r) { return r.ok; }, function () { return false; });
    },
};
