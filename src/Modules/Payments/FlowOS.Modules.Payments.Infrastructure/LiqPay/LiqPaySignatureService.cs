// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Queries;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FlowOS.Modules.Payments.Infrastructure.LiqPay;

public sealed class LiqPaySignatureService : ILiqPaySignatureService
{
    // An empty key is allowed at call time so the payments area resolves and renders when LiqPay
    // is unconfigured for a tenant; signing fails with a typed domain error only when actually attempted (#794).
    public string ComputeSignature(string data, string privateKey)
    {
        if (string.IsNullOrWhiteSpace(privateKey))
            throw new InvalidOperationException(DomainErrorCodes.Payment.LiqPayNotConfigured);

        var raw = privateKey + data + privateKey;
        // Workaround: LiqPay v3 API mandates SHA1 for signatures — the algorithm is externally dictated.
#pragma warning disable CA5350
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(raw));
#pragma warning restore CA5350
        return Convert.ToBase64String(hash);
    }

    public bool VerifySignature(string data, string signature, string privateKey)
        => ComputeSignature(data, privateKey) == signature;

    public string EncodeData(object payload)
    {
        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        });
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }
}
