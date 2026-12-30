// SPDX-License-Identifier: Apache-2.0
// #13165 — saves a text the page already holds as a file. The BOM lets a spreadsheet read Cyrillic as UTF-8.
export function downloadText(fileName, mediaType, text) {
    const url = URL.createObjectURL(new Blob(['\uFEFF', text], { type: `${mediaType};charset=utf-8` }));
    const link = document.createElement('a');
    link.href = url;
    link.download = fileName;
    link.click();
    // Safari starts the save after the click returns, so the address must outlive it.
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
}
