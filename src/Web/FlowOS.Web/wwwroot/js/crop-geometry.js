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

    var api = { clamp: clamp, cover: cover, zoomCeiling: zoomCeiling, frame: frame, sourceRect: sourceRect };

    root.flowosCropGeometry = api;
    // Present for a CommonJS host (a future node runner); harmless in the browser and in Jint, neither of
    // which defines `module`.
    if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(typeof globalThis !== 'undefined' ? globalThis : this);
