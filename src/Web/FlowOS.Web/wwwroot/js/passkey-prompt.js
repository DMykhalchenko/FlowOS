// SPDX-License-Identifier: Apache-2.0
// #5619 (component-canon §15) — a narrow bridge that reads CookieConsent's decided state so
// PasskeyPrompt.razor never reveals itself stacked behind the consent notice (both are bottom-anchored
// banners occupying the identical rectangle). Holds none of PasskeyPrompt's OWN state — that lives on
// the account, resolved server-side (IPasskeyPromptClient) — only reads consent.js's.
(function () {
    window.flowosPasskeyPrompt = {
        isConsentDecided: function () {
            return !!(window.flowosConsent && window.flowosConsent.get().decided);
        },
        // Fires at most once per page: PasskeyPrompt only calls this when isConsentDecided() was
        // already false, and consent, once decided, is never un-decided within the same circuit.
        onConsentChanged: function (dotNetRef) {
            window.addEventListener('flowos:consent-changed', function handler() {
                window.removeEventListener('flowos:consent-changed', handler);
                dotNetRef.invokeMethodAsync('OnConsentDecided');
            });
        }
    };
})();
