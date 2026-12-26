// SPDX-License-Identifier: Apache-2.0
// #5619 (component-canon §15) — a narrow bridge that reads CookieConsent's decided state so
// PasskeyPrompt.razor never reveals itself stacked behind the consent notice (both are bottom-anchored
// banners occupying the identical rectangle). Holds none of PasskeyPrompt's OWN state — that lives on
// the account, resolved server-side (IPasskeyPromptClient) — only reads consent.js's.
(function () {
    window.flowosPasskeyPrompt = {
        // Only a notice that can show itself is waited for. In the app the markup is the manager only (#11335) or absent, so a person who never
        // saw it on a public page stays undecided for good — and was never offered a passkey (#13551).
        isConsentDecided: function () {
            if (!document.querySelector('[data-cookie-consent]:not([data-cc-manager-only])')) return true;
            return !!(window.flowosConsent && window.flowosConsent.get().decided);
        },
        // D52-A1 — no offer on a device without a built-in authenticator (Face ID, fingerprint, Windows Hello).
        deviceCanHoldPasskey: function () {
            var credential = window.PublicKeyCredential;
            if (!credential || !credential.isUserVerifyingPlatformAuthenticatorAvailable) return Promise.resolve(false);
            return credential.isUserVerifyingPlatformAuthenticatorAvailable().catch(function () { return false; });
        },
        // passkey.js runs the ceremony and says here that it succeeded; the latest prompt replaces an earlier one's listener.
        onAdded: function (dotNetRef) {
            if (this.addedHandler) window.removeEventListener('flowos:passkey-added', this.addedHandler);
            this.addedHandler = function () { dotNetRef.invokeMethodAsync('OnPasskeyAdded').catch(function () { }); };
            window.addEventListener('flowos:passkey-added', this.addedHandler);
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
