// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// Verifies a monobank webhook's X-Sign against the key monobank publishes for the merchant.
/// </summary>
/// <remarks>
/// The key is resolved through <see cref="IMonobankPublicKeyCache"/>, never injected — but the TOKEN that
/// fetches it must be supplied by the caller, because GET /api/merchant/pubkey requires one and the
/// merchant token is per-tenant (#5051).
/// </remarks>
public interface IMonobankSignatureService
{
    Task<bool> VerifySignatureAsync(string body, string xSignBase64, string merchantToken, CancellationToken cancellationToken);
}
