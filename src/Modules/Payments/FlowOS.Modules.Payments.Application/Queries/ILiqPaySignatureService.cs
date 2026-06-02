namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// Computes and verifies LiqPay HMAC-SHA1 signatures.
/// Private key is injected via configuration — never hard-coded.
/// </summary>
public interface ILiqPaySignatureService
{
    string ComputeSignature(string data);
    bool VerifySignature(string data, string signature);
    string EncodeData(object payload);
}
