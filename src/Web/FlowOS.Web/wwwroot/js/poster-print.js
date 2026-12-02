// SPDX-License-Identifier: Apache-2.0
// #7632 (D52-X54) — «Друкувати» of the A5 poster: the browser's own print window, opened only once the fonts have loaded, so the paper
// gets the name and the title in their faces rather than in the fallback. «Зберегти як PDF» is a choice of that same window.
export async function printSheet() {
    if (document.fonts && document.fonts.ready) {
        await document.fonts.ready;
    }
    window.print();
}
