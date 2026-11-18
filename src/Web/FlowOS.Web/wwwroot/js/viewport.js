// SPDX-License-Identifier: Apache-2.0
// The one question a server-rendered component sometimes has to ask the browser: is the window at least this wide? Asked once, at the moment of a click (the way option-popover.js is),
// never as a subscription — the answer for a step that opens now is the answer for as long as that step is open.
export function isAtLeast(px) {
    return window.matchMedia('(min-width: ' + px + 'px)').matches;
}
