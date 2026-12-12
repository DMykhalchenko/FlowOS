// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Identity;

// The host of the sign-in page — the domain of the `@domain #code` line of a code SMS (D42-C4). It is a port because the
// application layer does not know the public origin; the host registers it from the one configured origin.
public interface ISmsAutofillDomain
{
    string? Domain { get; }
}
