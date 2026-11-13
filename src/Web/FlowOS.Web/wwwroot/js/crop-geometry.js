// SPDX-License-Identifier: Apache-2.0
// #3078 — the FlowUpload crop's geometry, as PURE ARITHMETIC over numbers.
//
// It lives apart from `app.js` for one reason: nothing could execute it. The rules below are what makes
// the crop a framing control rather than a magnifier (#3072) — the photo opens at `cover`, `cover` is the
// FLOOR, the ceiling is 1:1 of the source pixels — and every one of them was, until now, verifiable only
// by driving a real browser. bUnit has no canvas, no layout and no `naturalWidth`, and the component
// suite stubs `flowosCrop.apply`, so it returns the same string whether the crop frames or magnifies.
// #3072 shipped green with the crop magnifying every photo it touched.
//
// So: no DOM, no `document`, no element — inputs are numbers and outputs are numbers. That is what lets
// `CropGeometryTests` run this exact file inside `dotnet test`, rather than a C# port of it that could
// drift from what ships. The browser half (that the geometry is applied, that a drag delivers, that the
// canvas encodes) stays with `.claude/skills/verify/crop-claims.js`, which a pure function cannot cover.
(function (root) {
    function clamp(v, lo, hi) { return v < lo ? lo : (v > hi ? hi : v); }

    // The smallest scale at which the photo still fills the frame. This is the DEFAULT and the MINIMUM:
    // opening here means the person sees the most of their photo the destination can show, and panning
    // from here changes only what is in focus.
    function cover(W, H, NW, NH) {
        return Math.max(W / NW, H / NH);
    }

    // Never above 1:1 of the source. Past that the canvas would be inventing pixels, which is not what a
    // framing control was asked for. A photo already smaller than the frame gets no zoom range at all
    // (ceiling === 1) rather than a range that upscales.
    function zoomCeiling(coverScale) {
        return Math.max(1, 1 / coverScale);
    }

    // Where the photo sits behind the frame, given a focal point (cx, cy — a fraction of the image) and a
    // zoom multiplier over `cover`. Kept as a fraction rather than pixels because the stage is responsive:
    // a pixel offset silently means a different framing after a resize or a rotate.
    function frame(input) {
        var W = input.W, H = input.H, NW = input.NW, NH = input.NH;
        var coverScale = cover(W, H, NW, NH);
        var zMax = zoomCeiling(coverScale);
        var z = clamp(isFinite(input.z) ? input.z : 1, 1, zMax);

        var scale = coverScale * z;
        var dw = NW * scale, dh = NH * scale;

        var cx = clamp(isFinite(input.cx) ? input.cx : 0.5, 0, 1);
        var cy = clamp(isFinite(input.cy) ? input.cy : 0.5, 0, 1);

        // Clamped so the frame is always fully covered — an empty strip inside the frame is not a picture.
        var left = clamp(W / 2 - cx * dw, W - dw, 0);
        var top = clamp(H / 2 - cy * dh, H - dh, 0);

        return {
            cover: coverScale, zMax: zMax, z: z, scale: scale,
            dw: dw, dh: dh, left: left, top: top,
            // The focal point RE-DERIVED from the clamped position, so dragging past an edge cannot bank
            // up an invisible offset the photo must travel back through before it moves again.
            cx: (W / 2 - left) / dw,
            cy: (H / 2 - top) / dh
        };
    }

    // The region of the SOURCE image lying under the frame — what actually gets uploaded. Expressed in
    // the source's own pixels, which is what makes the result an extract rather than an enlargement.
    function sourceRect(input) {
        var W = input.W, H = input.H, NW = input.NW, NH = input.NH;
        var scale = input.scale, left = input.left, top = input.top;

        var sx = clamp(-left / scale, 0, NW);
        var sy = clamp(-top / scale, 0, NH);
        return {
            sx: sx, sy: sy,
            sw: clamp(W / scale, 1, NW - sx),
            sh: clamp(H / scale, 1, NH - sy)
        };
    }

    // The factor (<= 1) that brings the framed area's longer side down to `maxSide`. A phone's camera hands over
    // 12-50 MP; the crop extracts at SOURCE resolution (#3072), and that canvas re-encoded as JPEG is past the
    // 10 MB limit and past what a mobile browser's canvas can hold (a silent empty result). Nothing on a public
    // page is shown wider than `maxSide`, so the extra pixels cost the upload and buy nothing.
    function outputScale(sw, sh, maxSide) {
        var longest = Math.max(sw, sh);
        return longest > maxSide ? maxSide / longest : 1;
    }

    // #9156 — rotate and flip. The photo is turned by a quarter turn COUNTER-clockwise per step, and the
    // mirror is applied AFTER the turn, in the oriented picture, so "flip" always means left-right as the
    // person sees it. Orientation is carried as (rot, flip) and applied to the ORIGINAL pixels once, never
    // cumulatively on an already-turned copy, so a lossy re-encode is paid at most once.
    function orient(NW, NH, rot) {
        return ((rot % 4) + 4) % 2 === 1 ? { NW: NH, NH: NW } : { NW: NW, NH: NH };
    }

    // Canvas 2D matrix [x' = a·x + c·y + e, y' = b·x + d·y + f] taking source pixels to the oriented
    // picture, plus that picture's size.
    function orientMatrix(NW, NH, rot, flip) {
        var k = ((rot % 4) + 4) % 4;
        var m;
        if (k === 0) m = { a: 1, b: 0, c: 0, d: 1, e: 0, f: 0, W: NW, H: NH };
        else if (k === 1) m = { a: 0, b: -1, c: 1, d: 0, e: 0, f: NW, W: NH, H: NW };
        else if (k === 2) m = { a: -1, b: 0, c: 0, d: -1, e: NW, f: NH, W: NW, H: NH };
        else m = { a: 0, b: 1, c: -1, d: 0, e: NH, f: 0, W: NH, H: NW };
        if (flip) { m.a = -m.a; m.c = -m.c; m.e = m.W - m.e; }
        return m;
    }

    // Where the focal point lands after one quarter turn counter-clockwise, and after a mirror — so the
    // part of the photo the person was looking at stays in view when the picture turns under the frame.
    function rotateFocal(cx, cy) { return { cx: cy, cy: 1 - cx }; }
    function flipFocal(cx, cy) { return { cx: 1 - cx, cy: cy }; }

    // Wheel: a multiplier for the zoom, smooth across a notched wheel and a trackpad alike. `deltaMode` 1
    // is lines, which Firefox reports for a notched wheel.
    function wheelFactor(deltaY, deltaMode) {
        var dy = (deltaMode === 1 ? deltaY * 16 : deltaY);
        return Math.exp(-clamp(isFinite(dy) ? dy : 0, -400, 400) * 0.002);
    }

    // Pinch: the zoom follows the ratio of the finger spread now to the spread when the pinch began.
    function pinchZoom(z0, d0, d1) {
        return d0 > 0 && isFinite(d1) ? z0 * (d1 / d0) : z0;
    }

    // Keyboard: arrows move the photo (a fraction of the image, 10x with Shift), plus and minus zoom it.
    // The focal point moves OPPOSITE to the arrow, because the photo follows it — ArrowLeft brings the part
    // on the photo's right into frame. Returns null for a key that means nothing here.
    function keyStep(key, shift) {
        var step = shift ? 0.1 : 0.02;
        switch (key) {
            case 'ArrowLeft': return { dx: step, dy: 0, zoom: 1 };
            case 'ArrowRight': return { dx: -step, dy: 0, zoom: 1 };
            case 'ArrowUp': return { dx: 0, dy: step, zoom: 1 };
            case 'ArrowDown': return { dx: 0, dy: -step, zoom: 1 };
            case '+': case '=': return { dx: 0, dy: 0, zoom: 1.1 };
            case '-': case '_': return { dx: 0, dy: 0, zoom: 1 / 1.1 };
            default: return null;
        }
    }

    // `Free` frame: dragging a corner (sx, sy = -1 for the left/top edge, +1 for the right/bottom one)
    // changes the frame's proportion. The stage keeps its width — the sheet owns that — so the answer is
    // the aspect the dragged box would have, held between 1:3 and 3:1 so the frame cannot collapse.
    function frameRatio(W, H, dx, dy, sx, sy) {
        var w = Math.max(1, W + sx * dx), h = Math.max(1, H + sy * dy);
        return clamp(w / h, 1 / 3, 3);
    }

    var api = {
        clamp: clamp, cover: cover, zoomCeiling: zoomCeiling, frame: frame, sourceRect: sourceRect, outputScale: outputScale,
        orient: orient, orientMatrix: orientMatrix, rotateFocal: rotateFocal, flipFocal: flipFocal,
        wheelFactor: wheelFactor, pinchZoom: pinchZoom, keyStep: keyStep, frameRatio: frameRatio
    };

    root.flowosCropGeometry = api;
    // Present for a CommonJS host (a future node runner); harmless in the browser and in Jint, neither of
    // which defines `module`.
    if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(typeof globalThis !== 'undefined' ? globalThis : this);
