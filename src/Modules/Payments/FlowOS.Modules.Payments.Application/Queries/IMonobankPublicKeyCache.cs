// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// Supplies the ECDSA public key monobank signs its webhooks with, ready to import as PEM.
/// </summary>
/// <remarks>
/// Two things about GET /api/merchant/pubkey the previous version of this port got wrong (#5050/#5051):
///
/// It is AUTHENTICATED. X-Token is a required header — an unauthenticated call is a documented 400
/// ("Токен відсутній"), not a key. So a merchant token is a parameter here, not something an
/// implementation can hold on its own, because the token is per-tenant (#2141/#2346).
///
/// The response body is BASE64, not PEM: the doc calls it a "Base64-закодований ECDSA відкритий ключ",
/// and its own sample decodes to a -----BEGIN PUBLIC KEY----- block. Implementations return the DECODED
/// PEM, so no caller has to know that — passing the raw response to ECDsa.ImportFromPem throws.
///
/// Caching is what the provider asks for: "Ключ можна кешувати і робити запит на отримання нового, коли
/// верифікація підпису з поточним ключем перестане працювати. Кожного разу робити запит на отримання
/// ключа не треба." Invalidate is the second half of that sentence and is not optional — without it a key
/// rotation breaks every webhook permanently, which is the same silent outcome #5050 was.
/// </remarks>
public interface IMonobankPublicKeyCache
{
    /// <summary>PEM-encoded public key, fetched with <paramref name="merchantToken"/> and cached per token.</summary>
    Task<string> GetPublicKeyAsync(string merchantToken, CancellationToken cancellationToken);

    /// <summary>
    /// Drops the cached key for this token so the next Get re-fetches, and reports whether it actually
    /// dropped one. Called when a signature fails to verify — the provider-documented signal that the key
    /// may have rotated.
    /// </summary>
    /// <remarks>
    /// It returns false, and does nothing, when a re-fetch would not be worth making: the entry is too
    /// young to have rotated. That refusal is load-bearing, not an optimisation. /payments/mono/callback
    /// is ANONYMOUS, so anyone who knows an invoiceId can post garbage signatures in a loop; if each one
    /// evicted the key, each would also force an outbound GET to monobank, and monobank rate-limiting us
    /// (429) would then make the cache unfillable and take the merchant's REAL callbacks down with it. A
    /// forged callback must not be able to cost more than the occasional fetch.
    /// </remarks>
    bool Invalidate(string merchantToken);
}
