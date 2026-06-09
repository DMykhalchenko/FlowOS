using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Queries;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FlowOS.Modules.Payments.Infrastructure.LiqPay;

public sealed class LiqPaySignatureService : ILiqPaySignatureService
{
    private readonly string _privateKey;

    // An empty key is allowed at construction so the payments area resolves and renders when LiqPay
    // is unconfigured; signing fails with a typed domain error only when actually attempted (#794).
    public LiqPaySignatureService(string privateKey)
        => _privateKey = privateKey ?? string.Empty;

    public string ComputeSignature(string data)
    {
        if (string.IsNullOrWhiteSpace(_privateKey))
            throw new InvalidOperationException(DomainErrorCodes.Payment.LiqPayNotConfigured);

        var raw = _privateKey + data + _privateKey;
        // Workaround: LiqPay v3 API mandates SHA1 for signatures — the algorithm is externally dictated.
#pragma warning disable CA5350
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(raw));
#pragma warning restore CA5350
        return Convert.ToBase64String(hash);
    }

    public bool VerifySignature(string data, string signature)
        => ComputeSignature(data) == signature;

    public string EncodeData(object payload)
    {
        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
        });
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }
}
