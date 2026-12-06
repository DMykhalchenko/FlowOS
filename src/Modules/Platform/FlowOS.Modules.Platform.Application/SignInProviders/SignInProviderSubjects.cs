// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.SignInProviders;

namespace FlowOS.Modules.Platform.Application.SignInProviders;

// An audit entry names its subject by a Guid, and a provider has none: one fixed id per provider, so the entries
// of one provider are found together in the audit log. The values are the identity of a row in a log — never change one.
public static class SignInProviderSubjects
{
    public static Guid IdOf(SignInProviderKind provider) => provider switch
    {
        SignInProviderKind.Google => new Guid("5a1f0001-0000-4000-8000-000000000001"),
        SignInProviderKind.Facebook => new Guid("5a1f0001-0000-4000-8000-000000000002"),
        SignInProviderKind.Telegram => new Guid("5a1f0001-0000-4000-8000-000000000003"),
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
    };
}
