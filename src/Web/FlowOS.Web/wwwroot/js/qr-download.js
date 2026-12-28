// SPDX-License-Identifier: Apache-2.0
// #7634 — the QR of a space as a PNG, drawn here from the same path the page shows, so no image is loaded and nothing is rasterised on the server.
export function downloadPng(viewBoxSize, pathData, fileName) {
    const size = 1024;
    const canvas = document.createElement('canvas');
    canvas.width = size;
    canvas.height = size;
    const context = canvas.getContext('2d');
    context.fillStyle = '#fff';
    context.fillRect(0, 0, size, size);
    context.scale(size / viewBoxSize, size / viewBoxSize);
    context.fillStyle = '#000';
    context.fill(new Path2D(pathData));

    const link = document.createElement('a');
    link.href = canvas.toDataURL('image/png');
    link.download = fileName;
    link.click();
}
