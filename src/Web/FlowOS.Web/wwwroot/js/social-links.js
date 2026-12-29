// SPDX-License-Identifier: Apache-2.0
// SocialLinks (#7051) — the two things the editor cannot do from Blazor: write to the clipboard and move
// focus into the field a key just opened.
export async function copyText(text) {
    if (navigator.clipboard && navigator.clipboard.writeText) {
        try {
            await navigator.clipboard.writeText(text);
            return true;
        } catch {
            // Permission refused or no secure context: the full URL is already selectable in the field.
            return false;
        }
    }

    return false;
}

export function focusByName(name) {
    const el = document.querySelector(`input[name="${CSS.escape(name)}"]`);
    if (el) el.focus();
}

// A field open on arrival is brought to the middle of the screen. It takes focus only where there is a mouse: on an iPhone a field
// focused without a tap shows no keyboard, and the tap that follows does not open one either (#11161).
export function revealByName(name) {
    const el = document.querySelector(`input[name="${CSS.escape(name)}"]`);
    if (!el) return;
    el.scrollIntoView({ block: 'center' });
    if (window.matchMedia('(hover: hover)').matches) el.focus({ preventScroll: true });
}
