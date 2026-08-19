// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Queries;
using System.Security.Cryptography;
using System.Text;

namespace FlowOS.Modules.Payments.Infrastructure.Monobank;

public sealed class MonobankSignatureService : IMonobankSignatureService
{
    private readonly IMonobankPublicKeyCache _keyCache;

    public MonobankSignatureService(IMonobankPublicKeyCache keyCache) => _keyCache = keyCache;

    public bool VerifySignature(string body, string xSignBase64)
    {
        string pemKey;
        try
        {
            pemKey = _keyCache.GetPublicKeyAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        catch
        {
            throw new InvalidOperationException(DomainErrorCodes.Payment.MonobankNotConfigured);
        }

        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(pemKey);

            var bodyBytes = Encoding.UTF8.GetBytes(body);
            var sigBytes = Convert.FromBase64String(xSignBase64);

            return ecdsa.VerifyData(bodyBytes, sigBytes, HashAlgorithmName.SHA256);
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            return false;
        }
    }
}
