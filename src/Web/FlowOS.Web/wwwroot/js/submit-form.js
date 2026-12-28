// SPDX-License-Identifier: Apache-2.0
// #9392 — sends a checkout form the server has just drawn, so «Оплатити» takes one tap; the form's own key stays as the way in if this does not run.
export function submit(id) {
    const form = document.getElementById(id);
    if (form) form.requestSubmit();
}
