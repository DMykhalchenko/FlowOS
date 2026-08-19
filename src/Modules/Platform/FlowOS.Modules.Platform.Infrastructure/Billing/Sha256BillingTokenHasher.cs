// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.Modules.Platform.Application.Billing;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// SHA-256 lookup hash for a recurring token (#3180d). Deterministic and collision-resistant for the high-
// entropy provider token, which is all the token-hash index and card-level idempotency need. A SEPARATE
// platform type from Payments' Sha256ProviderTokenHasher — the two billing contexts share no code path.
public sealed class Sha256BillingTokenHasher : IBillingTokenHasher
{
    public string Hash(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexStringLower(bytes);
    }
}
