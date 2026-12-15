// SPDX-License-Identifier: Apache-2.0
// #2450 — the public practitioner profile's «Поділитись» key. Native share where the platform offers
// it (mobile primarily); clipboard copy as the universal fallback (desktop browsers largely lack
// navigator.share). Returns a result string so the caller can decide what feedback to show.
export async function shareOrCopy(url, title, text) {
    if (navigator.share) {
        try {
            await navigator.share(text ? { url, title, text } : { url, title });
            return 'shared';
        } catch (e) {
            if (e && e.name === 'AbortError') return 'cancelled';
            // Any other share failure (e.g. permission denied) falls through to clipboard below.
        }
    }

    // The click reaches the browser through the Blazor Server round trip, so Safari may no longer count it as a user gesture and refuse the write. A refusal is a result, never an exception:
    // an exception escaping a JS-interop call drops the circuit (prod S2, 2026-11-23, #11285).
    if (!(navigator.clipboard && navigator.clipboard.writeText) && !document.execCommand) return 'unsupported';

    return (await writeToClipboard(url)) ? 'copied' : 'failed';
}

// #7249 — copy only, never the native share sheet: for text the person is about to paste somewhere
// (the booking widget's code), a share sheet is the wrong tool. Returns whether the copy happened.
export async function copyText(text) {
    return writeToClipboard(text);
}

async function writeToClipboard(text) {
    if (navigator.clipboard && navigator.clipboard.writeText) {
        try {
            await navigator.clipboard.writeText(text);
            return true;
        } catch {
            // Refused (no user activation left, no permission): try the legacy copy before giving up.
        }
    }

    return legacyCopy(text);
}

// A selection copy inside the page works in the cases where the async clipboard API is refused; it too may be refused, and then the answer is false.
function legacyCopy(text) {
    const field = document.createElement('textarea');
    field.value = text;
    field.setAttribute('readonly', '');
    field.style.cssText = 'position:fixed;top:0;left:0;opacity:0;pointer-events:none';
    document.body.appendChild(field);
    try {
        field.select();
        field.setSelectionRange(0, text.length);
        return document.execCommand('copy') === true;
    } catch {
        return false;
    } finally {
        field.remove();
    }
}
