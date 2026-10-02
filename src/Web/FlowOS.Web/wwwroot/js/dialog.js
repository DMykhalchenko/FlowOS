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
    // A FlowSheet's content is drawn by the shell-root host one render AFTER its owner asks for focus
    // (component-canon §4d, #6831), so the element can be absent on the first try: wait for it, briefly.
    focus(id) {
        let frames = 0;
        const tryFocus = () => {
            const el = document.getElementById(id);
            if (el) {
                el.focus();
                return;
            }
            if (++frames < 20) requestAnimationFrame(tryFocus);
        };
        tryFocus();
    },
};
