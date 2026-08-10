using System.Security.Cryptography;
using System.Text;
using FlowOS.Web.Messenger;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #3858/PR #3861 review (Yoda) — VerifySignature computed HMAC-SHA256 against AppSecret without first
// checking the secret was configured. An empty/null key still produces a real hash, so a misconfigured
// deployment (AppSecret unset) would accept ANY payload whose signature was computed the same way —
// fail-OPEN instead of fail-CLOSED. Same class of hole MetaSignedRequest.Verify closed for the
// data-deletion callback (#3855): an unconfigured secret must be an honest refusal, not "everyone is
// authorised".
public sealed class MessengerWebhookSignatureTests
{
    private const string Body = "{\"object\":\"page\"}";

    private static string SignatureFor(string body, string secret)
    {
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body));
        return "sha256=" + Convert.ToHexStringLower(hash);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UnconfiguredSecret_FailsClosed_EvenWithAWellFormedSignature(string? appSecret)
    {
        // The signature below WOULD match if computed against the same empty/blank secret — the whole
        // point is that an attacker who knows the secret is unconfigured can trivially produce this.
        var signature = SignatureFor(Body, appSecret ?? string.Empty);

        Assert.False(MessengerWebhookEndpoints.VerifySignature(Body, signature, appSecret));
    }

    [Fact]
    public void ValidSignature_WithConfiguredSecret_Verifies()
    {
        const string secret = "a-real-app-secret";
        var signature = SignatureFor(Body, secret);

        Assert.True(MessengerWebhookEndpoints.VerifySignature(Body, signature, secret));
    }

    [Fact]
    public void WrongSecret_IsRejected()
    {
        var signature = SignatureFor(Body, "the-real-secret");

        Assert.False(MessengerWebhookEndpoints.VerifySignature(Body, signature, "a-different-secret"));
    }

    [Fact]
    public void TamperedBody_IsRejected()
    {
        const string secret = "a-real-app-secret";
        var signature = SignatureFor(Body, secret);

        Assert.False(MessengerWebhookEndpoints.VerifySignature("{\"object\":\"tampered\"}", signature, secret));
    }

    [Fact]
    public void MissingSignatureHeader_IsRejected()
    {
        Assert.False(MessengerWebhookEndpoints.VerifySignature(Body, null, "a-real-app-secret"));
    }

    [Fact]
    public void SignatureWithoutSha256Prefix_IsRejected()
    {
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes("a-real-app-secret"), Encoding.UTF8.GetBytes(Body));
        var bareHex = Convert.ToHexStringLower(hash);

        Assert.False(MessengerWebhookEndpoints.VerifySignature(Body, bareHex, "a-real-app-secret"));
    }
}
