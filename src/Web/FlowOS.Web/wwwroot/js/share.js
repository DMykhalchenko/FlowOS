// SPDX-License-Identifier: Apache-2.0
// #2450 — the public practitioner profile's «Поділитись» key. Native share where the platform offers
// it (mobile primarily); clipboard copy as the universal fallback (desktop browsers largely lack
// navigator.share). Returns a result string so the caller can decide what feedback to show.
export async function shareOrCopy(url, title) {
    if (navigator.share) {
        try {
            await navigator.share({ url, title });
            return 'shared';
        } catch (e) {
            if (e && e.name === 'AbortError') return 'cancelled';
            // Any other share failure (e.g. permission denied) falls through to clipboard below.
        }
    }

    if (navigator.clipboard && navigator.clipboard.writeText) {
        await navigator.clipboard.writeText(url);
        return 'copied';
    }

    return 'unsupported';
}
