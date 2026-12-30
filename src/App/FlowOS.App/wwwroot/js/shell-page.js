// SPDX-License-Identifier: Apache-2.0
/* global document -- the page of the web view */
// The page's <html lang> follows the language of the app, so a screen reader reads the page in the right one. The host does this on the server; the shell has a static page.
export function setLanguage(lang) {
    document.documentElement.lang = lang;
}

// The theme of the library's tokens; the host writes the same attribute on the server.
export function setTheme(theme) {
    document.documentElement.dataset.theme = theme;
}
