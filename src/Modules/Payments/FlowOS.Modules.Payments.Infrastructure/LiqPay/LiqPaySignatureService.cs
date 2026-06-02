using FlowOS.Modules.Payments.Application.Queries;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FlowOS.Modules.Payments.Infrastructure.LiqPay;

public sealed class LiqPaySignatureService : ILiqPaySignatureService
{
    private readonly string _privateKey;

    public LiqPaySignatureService(string privateKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(privateKey);
        _privateKey = privateKey;
    }

    public string ComputeSignature(string data)
    {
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
