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
// password toggle above; flips the stored theme via flowosTheme, which re-themes the public surface
// (#2234). The moon/sun glyph is swapped purely by CSS off the nearest [data-theme].
document.addEventListener('click', function (e) {
    var btn = e.target.closest('[data-theme-toggle]');
    if (btn === null || !window.flowosTheme)
        return;

    window.flowosTheme.set(window.flowosTheme.get() === 'dark' ? 'light' : 'dark');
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

    function imgOf(stage) { return stage.querySelector('.fu-crop-img'); }
    function clamp(v, lo, hi) { return v < lo ? lo : (v > hi ? hi : v); }
    function num(stage, key, def) { var v = parseFloat(stage.dataset[key]); return isFinite(v) ? v : def; }

    // Everything derivable from the photo and the frame is DERIVED, never stored. `zMax` in particular:
    // it is a function of the stage box, so a resize changes it — and a copy kept in the dataset would
    // then describe the previous geometry until something happened to rewrite it. Deriving it makes that
    // class of staleness unrepresentable rather than merely unlikely.
    function geom(stage) {
        var img = imgOf(stage);
        if (!img || !img.naturalWidth) return null;

        var box = stage.getBoundingClientRect();
        if (box.width === 0 || box.height === 0) return null;

        var cover = Math.max(box.width / img.naturalWidth, box.height / img.naturalHeight);
        return {
            img: img, W: box.width, H: box.height,
            NW: img.naturalWidth, NH: img.naturalHeight,
            cover: cover,
            // Never above 1:1 of the source: past that the canvas would be inventing pixels, which is not
            // something anybody asked a framing control to do. A photo already smaller than the frame gets
            // no zoom range at all rather than a range that upscales.
            zMax: Math.max(1, 1 / cover)
        };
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
        var g = geom(stage);
        if (g === null) return;

        var z = clamp(num(stage, 'z', 1), 1, g.zMax);
        var s = g.cover * z;
        var dw = g.NW * s, dh = g.NH * s;
        var cx = clamp(num(stage, 'cx', 0.5), 0, 1);
        var cy = clamp(num(stage, 'cy', 0.5), 0, 1);

        // Clamped so the frame is always fully covered — an empty strip inside the frame is not a picture.
        var left = clamp(g.W / 2 - cx * dw, g.W - dw, 0);
        var top = clamp(g.H / 2 - cy * dh, g.H - dh, 0);

        // Write the CLAMPED focal back, so dragging past an edge cannot bank up an invisible offset that
        // the photo then has to travel through before it moves again.
        stage.dataset.cx = (g.W / 2 - left) / dw;
        stage.dataset.cy = (g.H / 2 - top) / dh;
        stage.dataset.z = z;

        g.img.style.width = dw + 'px';
        g.img.style.height = dh + 'px';
        g.img.style.left = left + 'px';
        g.img.style.top = top + 'px';
    }

    function rangeFor(stage) {
        return document.querySelector('.fu-zoom-range[data-stage="' + stage.id + '"]');
    }

    function syncRange(stage) {
        var range = rangeFor(stage);
        if (range === null) return;

        var g = geom(stage);
        if (g === null) return;

        // A photo that cannot be zoomed without upscaling gets a DISABLED rail rather than a live control
        // that refuses every move — the second is indistinguishable from a broken one.
        range.disabled = g.zMax <= 1.001;
        range.value = range.disabled ? 0 : Math.round(((num(stage, 'z', 1) - 1) / (g.zMax - 1)) * 100);
    }

    document.addEventListener('pointerdown', function (e) {
        var stage = e.target.closest('.fu-crop');
        if (stage === null || stage.dataset.ready !== '1') return;

        drag = { stage: stage, x: e.clientX, y: e.clientY, cx: num(stage, 'cx', 0.5), cy: num(stage, 'cy', 0.5) };
        stage.setPointerCapture(e.pointerId);
        e.preventDefault();
    });

    document.addEventListener('pointermove', function (e) {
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

    document.addEventListener('pointerup', function () { drag = null; });
    document.addEventListener('pointercancel', function () { drag = null; });

    document.addEventListener('input', function (e) {
        var range = e.target.closest('.fu-zoom-range');
        if (range === null) return;

        var stage = document.getElementById(range.dataset.stage || '');
        if (stage === null) return;

        var g = geom(stage);
        if (g === null) return;

        stage.dataset.z = 1 + (parseFloat(range.value) / 100) * (g.zMax - 1);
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
            layout(active);
            syncRange(active);
        });
    });

    return {
        // Paint the picked file into the stage. Returns false when there is nothing to crop, so the
        // caller can fall back rather than sit in a cropping state with an empty frame.
        begin: function (inputId, stageId) {
            var input = document.getElementById(inputId);
            var stage = document.getElementById(stageId);
            if (!input || !stage || !input.files || input.files.length === 0) return false;

            var img = imgOf(stage);
            if (!img) return false;

            // Painting is ASYNCHRONOUS, so `begin` cannot report a decode failure by returning false —
            // it has already returned by then. A file the browser cannot paint (a PDF forced past the
            // accept list, a corrupt image) is marked on the stage instead, and `apply` refuses it.
            // Without this the sheet sat open over an empty stage with a confirm key that did nothing:
            // a silent dead end, which is worse than a rejection the person can read.
            stage.dataset.ready = '';
            stage.dataset.cx = 0.5;
            stage.dataset.cy = 0.5;
            stage.dataset.z = 1;

            var reader = new FileReader();
            reader.onload = function () {
                img.onload = function () {
                    // ONE mechanism for every shape, and re-applied on every pick: a shape with no
                    // declared aspect (`Free`) takes the photo's own, so the whole photo is in frame and
                    // nothing is cut unless the person zooms. Assigning unconditionally also clears the
                    // PREVIOUS photo's ratio — otherwise a second pick in the same editor kept the first
                    // one's frame until the new image decoded.
                    stage.style.aspectRatio = stage.dataset.aspect || (img.naturalWidth + ' / ' + img.naturalHeight);

                    stage.dataset.ready = '1';
                    active = stage;
                    layout(stage);
                    syncRange(stage);
                };
                img.onerror = function () { stage.dataset.ready = 'error'; };
                img.src = reader.result;
            };
            reader.onerror = function () { stage.dataset.ready = 'error'; };
            reader.readAsDataURL(input.files[0]);
            return true;
        },

        // The crop itself. Returns base64 of the framed area in `mime`, or null if the stage is not
        // ready — null rather than a zero-length string so C# cannot mistake "not ready" for "empty image".
        apply: function (stageId, mime, quality) {
            var stage = document.getElementById(stageId);
            if (!stage) return null;

            var img = imgOf(stage);
            // 'error' and 'not yet decoded' are DIFFERENT answers and must not collapse into one: the
            // first is final, the second is "ask again in a moment".
            if (stage.dataset.ready === 'error') return 'error';
            if (!img || !img.naturalWidth || !img.offsetWidth) return null;

            var box = stage.getBoundingClientRect();
            // Read the scale back off what is actually on screen, so what is cropped is exactly what the
            // person was looking at — rather than a second, independently-derived idea of the framing.
            var s = img.offsetWidth / img.naturalWidth;
            var sx = clamp(-img.offsetLeft / s, 0, img.naturalWidth);
            var sy = clamp(-img.offsetTop / s, 0, img.naturalHeight);
            var sw = clamp(box.width / s, 1, img.naturalWidth - sx);
            var sh = clamp(box.height / s, 1, img.naturalHeight - sy);

            // The canvas is sized in SOURCE pixels, so the output carries the resolution the photo
            // actually had under the frame. `s <= 1` is guaranteed by the zoom clamp, which is what makes
            // this an extract rather than an enlargement (#3072).
            var canvas = document.createElement('canvas');
            canvas.width = Math.max(1, Math.round(sw));
            canvas.height = Math.max(1, Math.round(sh));
            canvas.getContext('2d').drawImage(img, sx, sy, sw, sh, 0, 0, canvas.width, canvas.height);

            // Re-encode to the SAME allowlisted type the server accepts. Handing back a type the server
            // refuses would reproduce #2651 one layer deeper, where the error is harder to trace.
            var url = canvas.toDataURL(mime, quality || 0.92);
            var comma = url.indexOf(',');
            return comma < 0 ? null : url.substring(comma + 1);
        }
    };
})();

// #2861 — the browser's IANA timezone (e.g. "Europe/Kyiv"), for quiet-hours capture. Falls back to "UTC"
// if the runtime cannot resolve one. Called from NotificationsSettingsBody via IJSRuntime.
window.flowosResolvedTimeZone = function () {
    try {
        return Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC';
    } catch (e) {
        return 'UTC';
    }
};
