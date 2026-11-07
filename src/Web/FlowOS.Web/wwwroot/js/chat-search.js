// SPDX-License-Identifier: Apache-2.0
// D52-H1 (#9746) — brings the message the search stands on to the middle of the chat's stream. The stream is a reversed scroller, so the browser's own scrollIntoView is the whole job; a person who
// asked for less motion gets the jump without the glide.
export function reveal(id) {
    const element = document.getElementById(id);
    if (!element) {
        return;
    }

    const reduced = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    element.scrollIntoView({ block: 'center', behavior: reduced ? 'auto' : 'smooth' });
}
