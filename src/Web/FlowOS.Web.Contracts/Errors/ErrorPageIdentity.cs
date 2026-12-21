// SPDX-License-Identifier: Apache-2.0

namespace FlowOS.Web.Errors;

// D32-E2 (DEC-292, #7529) — «кем вы вошли» on /error/403: a person who hits a page they cannot open must be able
// to tell whether it is the wrong ACCOUNT. The name and the masked phone are enough to recognise your own
// account and nothing else — the phone goes through PhoneMask, never whole.
public sealed record SignedInIdentity(string DisplayName, string? PhoneMasked, string? AvatarRef = null);

public interface IErrorPageIdentityClient
{
    // Null means the account no longer exists, or has neither a name nor a phone to show.
    Task<SignedInIdentity?> GetAsync(Guid userId, CancellationToken cancellationToken);
}
