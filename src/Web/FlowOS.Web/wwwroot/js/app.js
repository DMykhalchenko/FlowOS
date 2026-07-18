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

    function stageOf(el) { return el.closest('.fu-crop'); }
    function selOf(stage) { return stage.querySelector('.fu-crop-sel'); }

    // Selection is kept in PERCENT of the stage, not pixels: the stage is responsive (390px phone to a
    // wide desktop sheet) and a pixel rect silently means a different crop after a resize or rotate.
    function readRect(sel) {
        return {
            x: parseFloat(sel.dataset.x || '10'), y: parseFloat(sel.dataset.y || '10'),
            w: parseFloat(sel.dataset.w || '80'), h: parseFloat(sel.dataset.h || '80')
        };
    }

    function writeRect(stage, sel, r) {
        var shape = stage.dataset.shape || 'Free';
        var box = stage.getBoundingClientRect();

        if (shape === 'Square' || shape === 'Wide') {
            // Aspect is enforced in PIXELS then converted back, because equal percentages are not an
            // equal shape unless the stage happens to be square.
            var ratio = shape === 'Square' ? 1 : 16 / 9;
            var wPx = (r.w / 100) * box.width;
            var hPx = wPx / ratio;
            r.h = (hPx / box.height) * 100;
        }

        r.w = Math.max(10, Math.min(100, r.w));
        r.h = Math.max(10, Math.min(100, r.h));
        r.x = Math.max(0, Math.min(100 - r.w, r.x));
        r.y = Math.max(0, Math.min(100 - r.h, r.y));

        sel.dataset.x = r.x; sel.dataset.y = r.y; sel.dataset.w = r.w; sel.dataset.h = r.h;
        sel.style.left = r.x + '%'; sel.style.top = r.y + '%';
        sel.style.width = r.w + '%'; sel.style.height = r.h + '%';
    }

    document.addEventListener('pointerdown', function (e) {
        var handle = e.target.closest('.fu-handle');
        var sel = e.target.closest('.fu-crop-sel');
        if (sel === null) return;

        var stage = stageOf(sel);
        if (stage === null) return;

        drag = { stage: stage, sel: sel, resize: handle !== null, x: e.clientX, y: e.clientY, rect: readRect(sel) };
        sel.setPointerCapture(e.pointerId);
        e.preventDefault();
    });

    document.addEventListener('pointermove', function (e) {
        if (drag === null) return;

        var box = drag.stage.getBoundingClientRect();
        var dx = ((e.clientX - drag.x) / box.width) * 100;
        var dy = ((e.clientY - drag.y) / box.height) * 100;
        var r = { x: drag.rect.x, y: drag.rect.y, w: drag.rect.w, h: drag.rect.h };

        if (drag.resize) { r.w = drag.rect.w + dx; r.h = drag.rect.h + dy; }
        else { r.x = drag.rect.x + dx; r.y = drag.rect.y + dy; }

        writeRect(drag.stage, drag.sel, r);
        e.preventDefault();
    });

    document.addEventListener('pointerup', function () { drag = null; });
    document.addEventListener('pointercancel', function () { drag = null; });

    return {
        // Paint the picked file into the stage. Returns false when there is nothing to crop, so the
        // caller can fall back rather than sit in a cropping state with an empty frame.
        begin: function (inputId, stageId) {
            var input = document.getElementById(inputId);
            var stage = document.getElementById(stageId);
            if (!input || !stage || !input.files || input.files.length === 0) return false;

            var img = stage.querySelector('.fu-crop-img');
            var sel = selOf(stage);
            if (!img || !sel) return false;

            // Painting is ASYNCHRONOUS, so `begin` cannot report a decode failure by returning false —
            // it has already returned by then. A file the browser cannot paint (a PDF forced past the
            // accept list, a corrupt image) is marked on the stage instead, and `apply` refuses it.
            // Without this the sheet sat open over an empty stage with a confirm key that did nothing:
            // a silent dead end, which is worse than a rejection the person can read.
            stage.dataset.ready = '';
            var reader = new FileReader();
            reader.onload = function () {
                img.onload = function () { stage.dataset.ready = '1'; writeRect(stage, sel, readRect(sel)); };
                img.onerror = function () { stage.dataset.ready = 'error'; };
                img.src = reader.result;
            };
            reader.onerror = function () { stage.dataset.ready = 'error'; };
            reader.readAsDataURL(input.files[0]);
            return true;
        },

        // The crop itself. Returns base64 of the cropped image in `mime`, or null if the stage is not
        // ready — null rather than a zero-length string so C# cannot mistake "not ready" for "empty image".
        apply: function (stageId, mime, quality) {
            var stage = document.getElementById(stageId);
            if (!stage) return null;

            var img = stage.querySelector('.fu-crop-img');
            var sel = selOf(stage);
            // 'error' and 'not yet decoded' are DIFFERENT answers and must not collapse into one: the
            // first is final, the second is "ask again in a moment".
            if (stage.dataset.ready === 'error') return 'error';
            if (!img || !sel || !img.naturalWidth) return null;

            var r = readRect(sel);
            var sx = (r.x / 100) * img.naturalWidth;
            var sy = (r.y / 100) * img.naturalHeight;
            var sw = (r.w / 100) * img.naturalWidth;
            var sh = (r.h / 100) * img.naturalHeight;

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
