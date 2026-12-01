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

// #2933 — crop-before-upload for FlowUpload.
//
// The ORIGINAL never crosses the wire. This is Blazor Server: reading the picked file into .NET would
// push every byte over SignalR just to send a smaller image back, so the file is read here, painted
// here, cropped here, and only the CROPPED bytes return to C#. A 5 MB pick costs the circuit nothing.
//
// Delegated listeners + a window function, for the same CSP reason as the toggles above: `script-src
// 'self'` blocks inline on* handlers, so the markup cannot call any of this directly (#602).
window.flowosCrop = (function () {
    var drag = null;
    var geometry = window.flowosCropGeometry;

    // #9156 — what the picked photo is, per stage: the decoded ORIGINAL and how it is turned. The display
    // image is derived from these; `apply` draws from the original, so a turn costs no extra encode.
    var photos = {};
    var pointers = {};
    var pinch = null;
    var tap = null;

    function imgOf(stage) { return stage.querySelector('.fu-crop-img'); }
    function num(stage, key, def) { var v = parseFloat(stage.dataset[key]); return isFinite(v) ? v : def; }

    // #3078 — the ARITHMETIC lives in `crop-geometry.js`, as pure functions over numbers, so `dotnet test`
    // can execute the very code that ships instead of a C# port of it that could drift. What stays here is
    // the DOM half: measuring the stage, reading the dataset, writing styles.
    //
    // Everything derivable from the photo and the frame is DERIVED, never stored. `zMax` in particular:
    // it is a function of the stage box, so a resize changes it — and a copy kept in the dataset would
    // then describe the previous geometry until something happened to rewrite it. Deriving it makes that
    // class of staleness unrepresentable rather than merely unlikely.
    function measure(stage) {
        var img = imgOf(stage);
        if (!img || !img.naturalWidth) return null;

        var box = stage.getBoundingClientRect();
        if (box.width === 0 || box.height === 0) return null;

        return { img: img, W: box.width, H: box.height, NW: img.naturalWidth, NH: img.naturalHeight };
    }

    // The photo's placement is kept as a FOCAL POINT (cx, cy — a fraction of the image) plus a zoom
    // multiplier, never as pixels: the stage is responsive (390px phone to a wide desktop sheet) and a
    // pixel offset silently means a different framing after a resize or a rotate.
    //
    // #3072 — `z` is a multiplier over `cover`, so z=1 is "the most of this photo the frame can show".
    // It is the FLOOR, not a midpoint: framing must never magnify by default, because the first version
    // of this control made positioning and zooming the same gesture and every precise crop came back
    // blown up.
    function layout(stage) {
        var m = measure(stage);
        if (m === null) return;

        var g = geometry.frame({
            W: m.W, H: m.H, NW: m.NW, NH: m.NH,
            cx: num(stage, 'cx', 0.5), cy: num(stage, 'cy', 0.5), z: num(stage, 'z', 1)
        });

        // Write the CLAMPED focal back, so dragging past an edge cannot bank up an invisible offset that
        // the photo then has to travel through before it moves again.
        stage.dataset.cx = g.cx;
        stage.dataset.cy = g.cy;
        stage.dataset.z = g.z;

        m.img.style.width = g.dw + 'px';
        m.img.style.height = g.dh + 'px';
        m.img.style.left = g.left + 'px';
        m.img.style.top = g.top + 'px';

        refreshCover(stage);
    }

    // D52-G1, DEC-424 (boards CoverFocus, SpaceCoverFocus) — on the cover's screen a tap on the photo puts a POINT (fx, fy: fractions of the
    // framed photo, the stage being the frame) and «Обкладинка · як побачать» shows the framed photo cut the way each place shows it, around that point.
    function isCover(stage) { return stage.dataset.cover === '1'; }

    function placeFocus(stage) {
        var mark = stage.querySelector('.fu-crop-focus');
        if (!mark) return;
        mark.style.setProperty('left', (num(stage, 'fx', 0.5) * 100) + '%');
        mark.style.setProperty('top', (num(stage, 'fy', 0.5) * 100) + '%');
    }

    var coverFrames = {};
    function refreshCover(stage) {
        if (!isCover(stage)) return;
        placeFocus(stage);
        if (coverFrames[stage.id]) return;
        // A drag lays out many times a frame; the previews are repainted once per frame, from a small copy of what the frame holds.
        coverFrames[stage.id] = requestAnimationFrame(function () {
            delete coverFrames[stage.id];
            if (!stage.isConnected) return;
            var canvas = renderFramed(stage, 480);
            if (canvas === null) return;
            var url = canvas.toDataURL('image/jpeg', 0.8);
            var position = (num(stage, 'fx', 0.5) * 100) + '% ' + (num(stage, 'fy', 0.5) * 100) + '%';
            document.querySelectorAll('.fu-cover-img[data-stage="' + stage.id + '"]').forEach(function (shown) {
                shown.src = url;
                shown.style.setProperty('object-position', position);
            });
        });
    }

    function setFocus(stage, fx, fy) {
        stage.dataset.fx = geometry.clamp(fx, 0, 1);
        stage.dataset.fy = geometry.clamp(fy, 0, 1);
        refreshCover(stage);
    }

    function orientationOf(stage) {
        var st = photos[stage.id];
        return st ? { rot: st.rot, flip: st.flip } : { rot: 0, flip: false };
    }

    // The ORIENTED photo drawn onto a fresh canvas — the original pixels, turned once.
    function orientedCanvas(stage) {
        var st = photos[stage.id];
        var m = geometry.orientMatrix(st.orig.naturalWidth, st.orig.naturalHeight, st.rot, st.flip);
        var canvas = document.createElement('canvas');
        canvas.width = m.W;
        canvas.height = m.H;
        var ctx = canvas.getContext('2d');
        ctx.setTransform(m.a, m.b, m.c, m.d, m.e, m.f);
        ctx.drawImage(st.orig, 0, 0);
        return canvas;
    }

    // `Free` takes the proportion the person chose, or the oriented photo's own until they choose.
    function applyAspect(stage, img) {
        var ratio = parseFloat(stage.dataset.ratio);
        stage.style.aspectRatio = isFinite(ratio) && ratio > 0
            ? String(ratio)
            : (stage.dataset.aspect || (img.naturalWidth + ' / ' + img.naturalHeight));
        fit(stage);
    }

    // A tall frame (a portrait photo, or a photo turned onto its side) would push the keys below the fold.
    // The frame keeps its proportion and gives up WIDTH instead, centred; the stage is measured by what is
    // on screen everywhere else, so nothing downstream needs to know.
    function fit(stage) {
        var parts = String(stage.style.aspectRatio).split('/');
        var r = parseFloat(parts[0]) / (parts.length > 1 ? parseFloat(parts[1]) : 1);
        stage.style.width = '';
        // What a full-width block gets, measured with the width cleared: the parent's padding is not room.
        var room = stage.getBoundingClientRect().width;
        if (!isFinite(r) || r <= 0 || room === 0) return;
        stage.style.width = Math.min(room, window.innerHeight * 0.46 * r) + 'px';
    }

    function markRatio(stage, name) {
        var group = document.querySelector('.fu-ratios[data-stage="' + stage.id + '"]');
        if (group === null) return;
        group.querySelectorAll('.fu-ratio').forEach(function (b) {
            b.setAttribute('aria-pressed', b.dataset.ratio === name ? 'true' : 'false');
        });
    }

    // Turn or mirror the photo. The focal point is carried through so the part the person was looking at
    // stays under the frame; the display image is re-rendered from the original.
    function reorient(stage, action) {
        var st = photos[stage.id];
        var img = imgOf(stage);
        if (!st || !img || stage.dataset.ready !== '1') return;

        var f = { cx: num(stage, 'cx', 0.5), cy: num(stage, 'cy', 0.5) };
        if (action === 'rotate') { st.rot = (st.rot + 1) % 4; f = geometry.rotateFocal(f.cx, f.cy); }
        else { st.flip = !st.flip; f = geometry.flipFocal(f.cx, f.cy); }
        stage.dataset.cx = f.cx;
        stage.dataset.cy = f.cy;

        var canvas = st.rot === 0 && !st.flip ? null : orientedCanvas(stage);
        stage.dataset.ready = '';
        img.onload = function () {
            stage.dataset.ready = '1';
            // A proportion the person chose survives the turn; "as the photo is" follows the new shape.
            if (!stage.dataset.ratio) applyAspect(stage, img);
            layout(stage);
            syncRange(stage);
        };
        img.src = st.rot === 0 && !st.flip ? st.src : canvas.toDataURL(st.mime, 0.92);
    }

    function setZoom(stage, z) {
        stage.dataset.z = z;
        layout(stage);
        syncRange(stage);
    }

    function rangeFor(stage) {
        return document.querySelector('.fu-zoom-range[data-stage="' + stage.id + '"]');
    }

    // FlowSlider's filled part is a custom property (WebKit has no ::-webkit-slider-progress, CSP forbids an inline
    // style): written here for every slider the circuit renders or moves, through the CSSOM, which CSP allows.
    function setSliderFill(range) {
        var min = parseFloat(range.min) || 0;
        var max = parseFloat(range.max);
        var span = (isNaN(max) ? 100 : max) - min;
        var value = span > 0 ? ((parseFloat(range.value) - min) / span) * 100 : 0;
        range.style.setProperty('--flow-slider-fill', Math.max(0, Math.min(100, value)) + '%');
    }

    function syncSliders(root) {
        if (!root.querySelectorAll) return;
        if (root.matches && root.matches('.flow-slider')) setSliderFill(root);
        root.querySelectorAll('.flow-slider').forEach(setSliderFill);
    }

    document.addEventListener('input', function (e) {
        if (e.target.classList && e.target.classList.contains('flow-slider')) setSliderFill(e.target);
    });

    new MutationObserver(function (records) {
        records.forEach(function (r) {
            if (r.type === 'attributes') { if (r.target.classList.contains('flow-slider')) setSliderFill(r.target); }
            else r.addedNodes.forEach(syncSliders);
        });
    }).observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['value', 'min', 'max'] });

    document.addEventListener('DOMContentLoaded', function () { syncSliders(document); });

    function syncRange(stage) {
        var range = rangeFor(stage);
        if (range === null) return;

        var m = measure(stage);
        if (m === null) return;

        var zMax = geometry.zoomCeiling(geometry.cover(m.W, m.H, m.NW, m.NH));

        // A photo that cannot be zoomed without upscaling gets a DISABLED rail rather than a live control
        // that refuses every move — the second is indistinguishable from a broken one.
        range.disabled = zMax <= 1.001;
        range.value = range.disabled ? 0 : Math.round(((num(stage, 'z', 1) - 1) / (zMax - 1)) * 100);
        setSliderFill(range);
    }

    document.addEventListener('pointerdown', function (e) {
        var stage = e.target.closest('.fu-crop');
        if (stage === null || stage.dataset.ready !== '1') return;

        stage.focus({ preventScroll: true });
        pointers[e.pointerId] = { x: e.clientX, y: e.clientY };
        stage.setPointerCapture(e.pointerId);
        e.preventDefault();

        var ids = Object.keys(pointers);
        if (ids.length === 2) {
            // A second finger turns the pan into a pinch; the pan is dropped so the two do not fight.
            drag = null;
            var a = pointers[ids[0]], b = pointers[ids[1]];
            pinch = { stage: stage, d0: Math.hypot(a.x - b.x, a.y - b.y), z0: num(stage, 'z', 1) };
            tap = null;
            return;
        }

        tap = { stage: stage, id: e.pointerId, x: e.clientX, y: e.clientY, t: Date.now() };

        drag = { stage: stage, x: e.clientX, y: e.clientY, cx: num(stage, 'cx', 0.5), cy: num(stage, 'cy', 0.5) };
    });

    document.addEventListener('pointermove', function (e) {
        if (pointers[e.pointerId]) pointers[e.pointerId] = { x: e.clientX, y: e.clientY };

        if (pinch !== null) {
            var ids = Object.keys(pointers);
            if (ids.length >= 2) {
                var a = pointers[ids[0]], b = pointers[ids[1]];
                setZoom(pinch.stage, geometry.pinchZoom(pinch.z0, pinch.d0, Math.hypot(a.x - b.x, a.y - b.y)));
                e.preventDefault();
            }
            return;
        }

        if (drag === null) return;

        var img = imgOf(drag.stage);
        if (!img || !img.offsetWidth) return;

        // Dragging RIGHT moves the photo right, which brings the part on its LEFT into frame — hence the
        // sign. The photo follows the finger; the frame never moves.
        drag.stage.dataset.cx = drag.cx - (e.clientX - drag.x) / img.offsetWidth;
        drag.stage.dataset.cy = drag.cy - (e.clientY - drag.y) / img.offsetHeight;
        layout(drag.stage);
        e.preventDefault();
    });

    function release(e) {
        // A touch that did not move is a TAP, not a drag of the photo: on the cover's screen it puts the point there.
        if (tap !== null && tap.id === e.pointerId && e.type === 'pointerup' && isCover(tap.stage)
            && Math.hypot(e.clientX - tap.x, e.clientY - tap.y) < 6 && Date.now() - tap.t < 600) {
            var box = tap.stage.getBoundingClientRect();
            if (box.width > 0 && box.height > 0) setFocus(tap.stage, (e.clientX - box.left) / box.width, (e.clientY - box.top) / box.height);
        }
        if (tap !== null && tap.id === e.pointerId) tap = null;
        delete pointers[e.pointerId];
        drag = null;
        if (Object.keys(pointers).length < 2) pinch = null;
    }
    document.addEventListener('pointerup', release);
    document.addEventListener('pointercancel', release);

    // The wheel zooms the photo under the pointer's stage, not the page.
    document.addEventListener('wheel', function (e) {
        var stage = e.target.closest ? e.target.closest('.fu-crop') : null;
        if (stage === null || stage.dataset.ready !== '1') return;

        e.preventDefault();
        setZoom(stage, num(stage, 'z', 1) * geometry.wheelFactor(e.deltaY, e.deltaMode));
    }, { passive: false });

    // Keyboard: arrows move the photo, plus and minus zoom it.
    document.addEventListener('keydown', function (e) {
        var stage = e.target.closest ? e.target.closest('.fu-crop') : null;
        if (stage === null || stage.dataset.ready !== '1') return;

        // Alt + an arrow moves the cover's point (the keyboard way to what a tap does); a plain arrow moves the photo.
        if (e.altKey && isCover(stage)) {
            var d = { ArrowLeft: [-0.05, 0], ArrowRight: [0.05, 0], ArrowUp: [0, -0.05], ArrowDown: [0, 0.05] }[e.key];
            if (d) {
                e.preventDefault();
                setFocus(stage, num(stage, 'fx', 0.5) + d[0], num(stage, 'fy', 0.5) + d[1]);
            }
            return;
        }

        var step = geometry.keyStep(e.key, e.shiftKey);
        if (step === null) return;

        e.preventDefault();
        stage.dataset.cx = num(stage, 'cx', 0.5) + step.dx;
        stage.dataset.cy = num(stage, 'cy', 0.5) + step.dy;
        stage.dataset.z = num(stage, 'z', 1) * step.zoom;
        layout(stage);
        syncRange(stage);
    });

    // Rotate, flip and the ratio presets. Delegated, like the rest: no inline handler (CSP), and no round
    // trip to the server — a turn is JS-only, so the original still never crosses the wire.
    document.addEventListener('click', function (e) {
        var btn = e.target.closest ? e.target.closest('.fu-crop-tool, .fu-ratio') : null;
        if (btn === null) return;

        var stage = document.getElementById(btn.dataset.stage || '');
        if (stage === null) return;

        if (btn.classList.contains('fu-crop-tool')) { reorient(stage, btn.dataset.action); return; }

        var img = imgOf(stage);
        if (!img || stage.dataset.ready !== '1') return;

        var name = btn.dataset.ratio;
        stage.dataset.ratio = name === 'free' ? '' : btn.dataset.value;
        applyAspect(stage, img);
        markRatio(stage, name);
        layout(stage);
        syncRange(stage);
    });

    document.addEventListener('input', function (e) {
        var range = e.target.closest('.fu-zoom-range');
        if (range === null) return;

        var stage = document.getElementById(range.dataset.stage || '');
        if (stage === null) return;

        var m = measure(stage);
        if (m === null) return;

        var zMax = geometry.zoomCeiling(geometry.cover(m.W, m.H, m.NW, m.NH));
        stage.dataset.z = 1 + (parseFloat(range.value) / 100) * (zMax - 1);
        layout(stage);
    });

    // Only the open editor is re-laid-out, and only once per frame: `resize` fires in a continuous stream
    // while a desktop window is dragged and on every mobile URL-bar show/hide, and a document-wide query
    // per event would be paid by every page in the app whether or not anything is being cropped.
    //
    // `syncRange` runs here too, not just `layout`. A resize changes the frame, which changes `cover`,
    // which changes the zoom ceiling — so the rail's own range moved even though nobody touched it.
    var active = null;
    var pendingResize = false;
    window.addEventListener('resize', function () {
        if (active === null || pendingResize) return;

        pendingResize = true;
        requestAnimationFrame(function () {
            pendingResize = false;
            if (active === null) return;
            fit(active);
            layout(active);
            syncRange(active);
        });
    });

    // D52-U1 (owner ruling 11.11, #10169) - after a file is picked the person always sees the work or the
    // failure, never silence. The state lives on the control's root (`.fu[data-pick]`, '' | 'opening' | 'failed')
    // and is written HERE, not by the circuit: the first thing a phone does after the picker is a round trip
    // to the server, and a dropped or stalled circuit is exactly the case where nothing could be said from C#.
    // CSS shows the line for each state (FlowUpload.razor.css).
    var pickTimers = {};
    var OPENING_LIMIT_MS = 20000;
    var DECODE_LIMIT_MS = 30000;

    // D52-U1 (#10178): a failure names WHAT failed, because the person's next move differs: 'noanswer' (the page did not answer - check the connection),
    // 'unreadable' (the photo cannot be opened - choose another), 'prepare' (the framed photo could not be encoded - try again). The line shown is the one whose
    // data-reason matches; the others stay hidden. Anything the script cannot tell apart is 'noanswer', never an accusation of the photo.
    function setPick(inputId, state, reason) {
        var input = document.getElementById(inputId);
        var control = input && input.closest('.fu');
        // A surface with a status row of its own marks it `data-fu-host`; the lines stand there, not in the tile.
        var root = control && (control.closest('[data-fu-host]') || control);
        if (!root) return;

        root.dataset.pick = state;
        if (state === 'failed') root.dataset.pickReason = reason || 'noanswer';
        else delete root.dataset.pickReason;

        // The live-region role goes on with the state, never at rest: a hidden line that already says "alert" is
        // an error on a page that has none (and what a test or a reader looking for errors would find).
        var opening = root.querySelector('.fu-pick-opening');
        if (opening) {
            if (state === 'opening') opening.setAttribute('role', 'status');
            else opening.removeAttribute('role');
        }
        root.querySelectorAll('.fu-pick-failed').forEach(function (line) {
            if (state === 'failed' && line.dataset.reason === root.dataset.pickReason) line.setAttribute('role', 'alert');
            else line.removeAttribute('role');
        });
    }

    function holdPick(inputId, ms, onExpire) {
        clearTimeout(pickTimers[inputId]);
        pickTimers[inputId] = setTimeout(onExpire, ms);
    }

    function releasePick(inputId) {
        clearTimeout(pickTimers[inputId]);
        delete pickTimers[inputId];
    }

    function failPick(inputId, why, reason) {
        releasePick(inputId);
        setPick(inputId, 'failed', reason);
        if (window.console && console.warn) console.warn('FlowUpload: the picked photo could not be opened (' + why + ')');
    }

    // The moment a crop-mode input gets a file - before Blazor has been told anything. A pick that never
    // reaches `begin` (no circuit, the sheet never drawn) ends in the failed line instead of in silence.
    document.addEventListener('change', function (e) {
        var input = e.target;
        if (!input || !input.classList || !input.classList.contains('fu-input') || input.dataset.crop !== '1') return;
        if (!input.files || input.files.length === 0) return;

        setPick(input.id, 'opening');
        holdPick(input.id, OPENING_LIMIT_MS, function () { failPick(input.id, 'no answer from the page', 'noanswer'); });
    });

    // What is under the frame, drawn at SOURCE resolution (`maxSide` caps the longest side), or null when the photo is not painted yet. One drawing for the upload
    // and for the cover's previews, so «як побачать» shows the very pixels that are saved.
    function renderFramed(stage, maxSide) {
        var img = imgOf(stage);
        if (!img || !img.naturalWidth || !img.offsetWidth) return null;

        var box = stage.getBoundingClientRect();
        // Read the scale back off what is actually on screen, so what is cropped is exactly what the
        // person was looking at — rather than a second, independently-derived idea of the framing.
        var r = geometry.sourceRect({
            W: box.width, H: box.height,
            NW: img.naturalWidth, NH: img.naturalHeight,
            scale: img.offsetWidth / img.naturalWidth,
            left: img.offsetLeft, top: img.offsetTop
        });

        // The canvas is sized in SOURCE pixels, so the output carries the resolution the photo
        // actually had under the frame. `s <= 1` is guaranteed by the zoom clamp, which is what makes
        // this an extract rather than an enlargement (#3072).
        var canvas = document.createElement('canvas');
        var out = geometry.outputScale(r.sw, r.sh, maxSide);
        canvas.width = Math.max(1, Math.round(r.sw * out));
        canvas.height = Math.max(1, Math.round(r.sh * out));
        // A turned photo is drawn from the oriented ORIGINAL, not from the re-encoded display copy.
        var o = orientationOf(stage);
        var from = o.rot === 0 && !o.flip ? img : orientedCanvas(stage);
        canvas.getContext('2d').drawImage(from, r.sx, r.sy, r.sw, r.sh, 0, 0, canvas.width, canvas.height);
        return canvas;
    }

    return {
        // The cover's point, «fx,fy» as fractions of the framed photo; null when this stage is not a cover's.
        focus: function (stageId) {
            var stage = document.getElementById(stageId);
            if (!stage || !isCover(stage)) return null;
            return num(stage, 'fx', 0.5) + ',' + num(stage, 'fy', 0.5);
        },

        // The picked photo was refused after framing (the browser could not encode it) and the surface wired no message of its own.
        failed: function (inputId) { failPick(inputId, 'the framed photo could not be encoded', 'prepare'); },

        // Paint the picked file into the stage. Returns false when there is nothing to crop, so the
        // caller can fall back rather than sit in a cropping state with an empty frame.
        begin: function (inputId, stageId, dotnet, url) {
            var input = document.getElementById(inputId);
            var stage = document.getElementById(stageId);
            // A stored photo (url) is read from its own address; a picked one from the input.
            var fromUrl = typeof url === 'string' && url.length > 0;
            if (!input || !stage || (!fromUrl && (!input.files || input.files.length === 0))) {
                failPick(inputId, !input ? 'no input' : !stage ? 'no stage' : 'no file in the input', !input || !stage ? 'noanswer' : 'unreadable');
                return false;
            }

            var img = imgOf(stage);
            if (!img) {
                failPick(inputId, 'no image element', 'noanswer');
                return false;
            }

            // The sheet is up: from here the stage's own veil (#10157) says "reading", and the line under the
            // trigger steps aside. A decode that fails or hangs is reported on the same terms - the sheet is
            // closed through C# and the failed line is what remains.
            setPick(inputId, '');
            var failed = false;
            function fail(why) {   // every call here is a photo the browser could not read or decode in time
                // The person closed the sheet while the photo was being read: nothing is owed to them any more.
                if (!stage.isConnected) { releasePick(inputId); return; }
                if (failed || stage.dataset.ready === '1') return;
                failed = true;
                stage.dataset.ready = 'error';
                failPick(inputId, why, 'unreadable');
                if (dotnet) dotnet.invokeMethodAsync('OnReadFailed').catch(function () { });
            }
            holdPick(inputId, DECODE_LIMIT_MS, function () { fail('not decoded in time'); });

            // Painting is ASYNCHRONOUS, so `begin` cannot report a decode failure by returning false —
            // it has already returned by then. A file the browser cannot paint (a PDF forced past the
            // accept list, a corrupt image) is marked on the stage instead, and `apply` refuses it.
            // Without this the sheet sat open over an empty stage with a confirm key that did nothing:
            // a silent dead end, which is worse than a rejection the person can read.
            stage.dataset.ready = '';
            stage.dataset.cx = 0.5;
            stage.dataset.cy = 0.5;
            stage.dataset.z = 1;
            stage.dataset.fx = 0.5;
            stage.dataset.fy = 0.5;
            stage.dataset.ratio = '';
            markRatio(stage, 'free');
            delete photos[stage.id];

            var reader = new FileReader();
            reader.onload = function () {
                img.onload = function () {
                    // ONE mechanism for every shape, and re-applied on every pick: a shape with no
                    // declared aspect (`Free`) takes the photo's own, so the whole photo is in frame and
                    // nothing is cut unless the person zooms. Assigning unconditionally also clears the
                    // PREVIOUS photo's ratio — otherwise a second pick in the same editor kept the first
                    // one's frame until the new image decoded.
                    stage.style.aspectRatio = stage.dataset.aspect || (img.naturalWidth + ' / ' + img.naturalHeight);
                    fit(stage);

                    // Later turns re-render from the ORIGINAL, a second decoded copy: the display image is
                    // replaced on every turn and could not be its own source.
                    var type = /^data:image\/(png|webp)/.exec(reader.result);
                    photos[stage.id] = {
                        orig: orig, src: reader.result, rot: 0, flip: false,
                        mime: type === null ? 'image/jpeg' : 'image/' + type[1]
                    };
                    releasePick(inputId);
                    stage.dataset.ready = '1';
                    active = stage;
                    layout(stage);
                    syncRange(stage);
                };
                img.onerror = function () { fail('the browser could not decode the photo'); };
                var orig = new Image();
                orig.onerror = img.onerror;
                orig.onload = function () { img.src = reader.result; };
                orig.src = reader.result;
            };
            reader.onerror = function () { fail('the file could not be read'); };
            if (!fromUrl) {
                reader.readAsDataURL(input.files[0]);
                return true;
            }

            // Same origin (`/media/…`), so the canvas is not tainted and the framed bytes can be read back.
            fetch(url, { credentials: 'same-origin' })
                .then(function (response) { if (!response.ok) throw new Error('status ' + response.status); return response.blob(); })
                .then(function (blob) { reader.readAsDataURL(blob); })
                .catch(function () { fail('the stored photo could not be read'); });
            return true;
        },

        // The crop itself. Returns base64 of the framed area in `mime`, or null if the stage is not
        // ready — null rather than a zero-length string so C# cannot mistake "not ready" for "empty image".
        apply: function (stageId, mime, quality) {
            var stage = document.getElementById(stageId);
            if (!stage) return null;

            // 'error' and 'not yet decoded' are DIFFERENT answers and must not collapse into one: the
            // first is final, the second is "ask again in a moment".
            if (stage.dataset.ready === 'error') return 'error';

            var canvas = renderFramed(stage, 2560);
            if (canvas === null) return null;

            // Re-encode to the SAME allowlisted type the server accepts. Handing back a type the server
            // refuses would reproduce #2651 one layer deeper, where the error is harder to trace.
            var url = canvas.toDataURL(mime, quality || 0.92);
            var comma = url.indexOf(',');
            // A canvas the browser could not hold encodes to "data:," — an empty payload, which C# reads as
            // «not decoded yet» and waits on for ever. It is a failure, said as one.
            if (comma < 0 || comma === url.length - 1) return 'error';
            return url.substring(comma + 1);
        }
    };
})();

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

// #7381 — an <img data-hide-on-error> whose request failed (a missing blob, a blocked or dropped request) is marked data-load-failed, and the
// component's own CSS removes it: a failed image is then exactly an image that was never there. Delegated and in the CAPTURE phase because `error`
// does not bubble; a plain listener rather than an inline onerror because CSP `script-src 'self'` forbids that and the public pages are static SSR
// with no circuit. The sweep covers an image that failed before this script ran (its error event is gone). The attribute is not one Blazor tracks,
// so a re-render does not undo it.
(function () {
    function markFailed(img) {
        img.setAttribute('data-load-failed', '');
    }

    document.addEventListener('error', function (e) {
        var t = e.target;
        if (t instanceof HTMLImageElement && t.hasAttribute('data-hide-on-error'))
            markFailed(t);
    }, true);

    function sweep() {
        var images = document.querySelectorAll('img[data-hide-on-error]');
        for (var i = 0; i < images.length; i++) {
            var img = images[i];
            if (img.complete && img.naturalWidth === 0 && img.getAttribute('src'))
                markFailed(img);
        }
    }

    document.addEventListener('DOMContentLoaded', sweep);
    window.addEventListener('load', sweep);
}());

// FlowSegmented (D52-K10): the arrow keys choose the next segment and the focus follows it — Blazor re-renders the buttons, the browser keeps the old one focused otherwise.
// #10923 — the raised pill of the view switch sits under the chosen cell as MEASURED, not as an equal slot: the cells are as wide as their labels (a system text scale, a long label), and a switch that does
// not fit its box scrolls, keeping the chosen cell in view. Re-measured when the group or a cell changes size. The custom properties are set through CSSOM (a style ATTRIBUTE in markup is refused by CSP).
window.flowSegmentedPlace = function (group) {
    if (!group) return;
    var place = function () {
        var on = group.querySelector('.seg-item.seg-on');
        if (!on) return;
        group.style.setProperty('--seg-x', on.offsetLeft + 'px');
        group.style.setProperty('--seg-w', on.offsetWidth + 'px');
        if (group.scrollWidth > group.clientWidth) {
            var left = on.offsetLeft - 8;
            var right = on.offsetLeft + on.offsetWidth + 8;
            if (left < group.scrollLeft) group.scrollLeft = Math.max(0, left);
            else if (right > group.scrollLeft + group.clientWidth) group.scrollLeft = right - group.clientWidth;
        }
    };
    place();
    if (!group._flowSegObserver && typeof ResizeObserver !== 'undefined') {
        var observer = new ResizeObserver(place);
        observer.observe(group);
        group.querySelectorAll('.seg-item').forEach(function (item) { observer.observe(item); });
        group._flowSegObserver = observer;
    }
};

// #10923 — the city a guest chose in the catalogue, kept in this browser so the phone's city chips lead with it next time. Reading and writing are guarded: storage can be blocked or full.
window.flowosVisitorCityGet = function () {
    try { return window.localStorage.getItem('flowos-visitor-city'); } catch { return null; }
};
window.flowosVisitorCitySet = function (city) {
    try { window.localStorage.setItem('flowos-visitor-city', city); } catch { /* storage blocked or full: the order stays as it was */ }
};

window.flowSegmentedFocus = function (group, index) {
    if (!group) return;
    var radios = group.querySelectorAll('[role="radio"]');
    if (radios[index]) radios[index].focus();
};
