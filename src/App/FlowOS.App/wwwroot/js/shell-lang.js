// SPDX-License-Identifier: Apache-2.0
/* global document -- the page of the web view */
// The page's <html lang> follows the language of the app, so a screen reader reads the page in the right one. The host does this on the server; the shell has a static page.
export function setLanguage(lang) {
    document.documentElement.lang = lang;
}
