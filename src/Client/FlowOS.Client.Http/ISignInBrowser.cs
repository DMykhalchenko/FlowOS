// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.ClientHttp;

// Opens an address in the SYSTEM browser (never the BlazorWebView: ADR-0032, so passkeys and the web's own sign-in pages work unchanged). The shell implements it.
public interface ISignInBrowser
{
    Task OpenAsync(Uri address, CancellationToken cancellationToken);
}
