// SPDX-License-Identifier: Apache-2.0
// The one answer to «does this person want movement?» for code that has to WAIT for an exit animation (#9448).
export function prefersReducedMotion() {
    return matchMedia('(prefers-reduced-motion: reduce)').matches;
}
