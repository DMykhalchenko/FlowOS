// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// Mints the bearer token a <c>DataExportDeliveryLink</c> is handed over with.
/// </summary>
/// <remarks>
/// It lives here, not in the domain, for the reason <c>DataExportDeliveryLink</c> states: the token is
/// supplied to <c>Issue</c> by its caller, because a domain type reaching for a random source would be
/// untestable at exactly the boundaries that matter. Same contract, same strength and encoding as
/// <c>TelegramCredentialCode</c> — 32 bytes of cryptographic randomness in base64url, URL-safe because
/// this one travels as a query-string parameter.
/// </remarks>
public static class DataExportLinkToken
{
    private const int TokenBytes = 32;

    public static string Generate() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(TokenBytes))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
