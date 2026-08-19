// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// Computes and verifies LiqPay HMAC-SHA1 signatures.
/// The private key is per-tenant (#2141/#2346) — resolved by the caller via
/// IPaymentProviderCredentialResolver and passed in per call; never held as instance state.
/// </summary>
public interface ILiqPaySignatureService
{
    string ComputeSignature(string data, string privateKey);
    bool VerifySignature(string data, string signature, string privateKey);
    string EncodeData(object payload);
}
