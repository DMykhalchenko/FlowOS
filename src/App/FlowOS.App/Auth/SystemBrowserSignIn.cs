// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using FlowOS.ClientHttp;

namespace FlowOS.App.Auth;

// The sign-in opens in the system browser (Custom Tabs on Android), never in the BlazorWebView: passkeys and the web's own sign-in pages work there unchanged (ADR-0032).
// The answer comes back as the https app link the intent filter of MainActivity catches.
internal sealed class SystemBrowserSignIn(ShellBrowser browser) : ISignInBrowser
{
    public Task OpenAsync(Uri address, CancellationToken cancellationToken) => browser.OpenAsync(address, answersTheApp: true);
}
