// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// Verifies monobank webhook ECDSA signatures against the cached merchant public key.
/// Key is resolved from <see cref="IMonobankPublicKeyCache"/> — never injected directly.
/// </summary>
public interface IMonobankSignatureService
{
    bool VerifySignature(string body, string xSignBase64);
}
