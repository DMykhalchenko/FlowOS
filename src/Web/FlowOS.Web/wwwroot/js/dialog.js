// SPDX-License-Identifier: Apache-2.0
// Native <dialog> promote/dismiss — the top-layer mechanism a fixed/sticky ancestor's z-index
// cannot reach (same reason FlowUpload's crop step uses showModal(), #4146). Generalised out of
// that crop-specific module because TelegramSettingsBody's Revoke confirm (#4529) is a second,
// unrelated call site with no reason to duplicate it. No window.confirm anywhere in this app —
// it blocks the render thread and cannot be styled or localized.
window.flowosDialog = {
    show(id) {
        document.getElementById(id)?.showModal();
    },
    close(id) {
        document.getElementById(id)?.close();
    },
    focus(id) {
        document.getElementById(id)?.focus();
    },
};
