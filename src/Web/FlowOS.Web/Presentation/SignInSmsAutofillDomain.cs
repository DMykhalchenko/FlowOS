// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Identity;

namespace FlowOS.Web.Presentation;

// The domain of the `@domain #code` line of a code SMS is the host of the configured public origin — the origin the
// sign-in page is served at — so the two cannot drift (D42-C4). None configured → no line.
public sealed class SignInSmsAutofillDomain(IConfiguration configuration) : ISmsAutofillDomain
{
    public string? Domain =>
        PublicOrigin.Configured(configuration) is { } origin && Uri.TryCreate(origin, UriKind.Absolute, out var uri) ? uri.Host : null;
}
