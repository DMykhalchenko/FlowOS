// SPDX-License-Identifier: Apache-2.0
// #2933 — crop-before-upload for FlowUpload.
//
// The ORIGINAL never crosses the wire. This is Blazor Server: reading the picked file into .NET would
// push every byte over SignalR just to send a smaller image back, so the file is read here, painted
// here, cropped here, and only the CROPPED bytes return to C#. A 5 MB pick costs the circuit nothing.
//
// Delegated listeners + a window function, for the same CSP reason as the toggles in app.js: `script-src
// 'self'` blocks inline on* handlers, so the markup cannot call any of this directly (#602).
window.flowosCrop = (function () {
    var drag = null;
    var geometry = window.flowosCropGeometry;

    // #9156 — what the picked photo is, per stage: the decoded ORIGINAL and how it is turned. The display
    // image is derived from these; `apply` draws from the original, so a turn costs no extra encode.
    var photos = {};
    var keptPhotos = {};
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

        // #14115 — the framed photo stays in the browser under a name, for a picture that is drawn here (story-card.js); nothing of it is sent. 'kept', or null / 'error' with the meaning `apply` gives them.
        keep: function (stageId, name) {
            var stage = document.getElementById(stageId);
            if (!stage) return null;
            if (stage.dataset.ready === 'error') return 'error';

            var canvas = renderFramed(stage, 1920);
            if (canvas === null) return null;
            this.drop(name.split('.')[0]);
            keptPhotos[name] = canvas;
            return 'kept';
        },
        kept: function (name) { return keptPhotos[name] || null; },
        // `owner` or `owner.<number>`: one owner keeps one photo, and a new pick has a new name so that what draws it sees a change.
        drop: function (owner) {
            Object.keys(keptPhotos).forEach(function (name) { if (name.split('.')[0] === owner) delete keptPhotos[name]; });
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
