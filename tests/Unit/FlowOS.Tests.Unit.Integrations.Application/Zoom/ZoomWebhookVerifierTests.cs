// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.Modules.Integrations.Application.Zoom;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Application.Zoom;

// Z3 (#10375) — Zoom's webhook authenticity as its guide states it. The expected values are computed here with System.Security.Cryptography on its own, so a mistake in the verifier cannot agree with itself.
public sealed class ZoomWebhookVerifierTests
{
    private const string Secret = "test-secret-token";
    private const string Body = "{\"event\":\"meeting.participant_joined\",\"event_ts\":1626230691572,\"payload\":{}}";
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 18, 0, 0, TimeSpan.Zero);

    private static string Hex(string secret, string message)
        => Convert.ToHexString(new HMACSHA256(Encoding.UTF8.GetBytes(secret)).ComputeHash(Encoding.UTF8.GetBytes(message))).ToLowerInvariant();

    private static string Timestamp(DateTimeOffset at) => at.ToUnixTimeSeconds().ToString();

    [Fact]
    public void Sign_IsV0_AndTheHmacOfV0TimestampBody_AsTheGuideStatesIt()
    {
        var ts = Timestamp(Now);

        Assert.Equal("v0=" + Hex(Secret, $"v0:{ts}:{Body}"), ZoomWebhookVerifier.Sign(Secret, ts, Body));
    }

    [Fact]
    public void ATrueSignature_Passes()
    {
        var ts = Timestamp(Now);

        Assert.True(ZoomWebhookVerifier.IsAuthentic(Secret, ts, ZoomWebhookVerifier.Sign(Secret, ts, Body), Body, Now));
    }

    [Fact]
    public void ABodyChangedAfterSigning_IsRefused()
    {
        var ts = Timestamp(Now);
        var signature = ZoomWebhookVerifier.Sign(Secret, ts, Body);

        Assert.False(ZoomWebhookVerifier.IsAuthentic(Secret, ts, signature, Body.Replace("joined", "left"), Now));
    }

    [Fact]
    public void ASignatureMadeWithAnotherSecret_IsRefused()
    {
        var ts = Timestamp(Now);

        Assert.False(ZoomWebhookVerifier.IsAuthentic(Secret, ts, ZoomWebhookVerifier.Sign("another-secret", ts, Body), Body, Now));
    }

    [Fact]
    public void ADifferentTimestampThanTheOneSigned_IsRefused()
    {
        var signed = Timestamp(Now);

        Assert.False(ZoomWebhookVerifier.IsAuthentic(Secret, Timestamp(Now.AddSeconds(1)), ZoomWebhookVerifier.Sign(Secret, signed, Body), Body, Now));
    }

    [Theory]
    [InlineData(-301)]
    [InlineData(301)]
    public void ADeliveryOlderOrNewerThanFiveMinutes_IsRefusedEvenWithATrueSignature(int offsetSeconds)
    {
        var ts = Timestamp(Now.AddSeconds(offsetSeconds));

        Assert.False(ZoomWebhookVerifier.IsAuthentic(Secret, ts, ZoomWebhookVerifier.Sign(Secret, ts, Body), Body, Now));
    }

    [Theory]
    [InlineData(-299)]
    [InlineData(299)]
    public void ADeliveryWithinFiveMinutes_Passes(int offsetSeconds)
    {
        var ts = Timestamp(Now.AddSeconds(offsetSeconds));

        Assert.True(ZoomWebhookVerifier.IsAuthentic(Secret, ts, ZoomWebhookVerifier.Sign(Secret, ts, Body), Body, Now));
    }

    [Theory]
    [InlineData(null, "v0=abc")]
    [InlineData("", "v0=abc")]
    [InlineData("not-a-number", "v0=abc")]
    [InlineData("1626230691", null)]
    [InlineData("1626230691", "")]
    public void MissingOrMalformedHeaders_AreRefused(string? timestamp, string? signature)
    {
        Assert.False(ZoomWebhookVerifier.IsAuthentic(Secret, timestamp, signature, Body, Now));
    }

    [Fact]
    public void AnEmptySecret_NeverAuthenticatesAnything()
    {
        var ts = Timestamp(Now);

        Assert.False(ZoomWebhookVerifier.IsAuthentic(string.Empty, ts, ZoomWebhookVerifier.Sign(string.Empty, ts, Body), Body, Now));
    }

    [Fact]
    public void TheChallengeAnswer_IsTheHmacHexOfThePlainToken_KeyedByTheSecretToken()
    {
        const string plain = "qgg8vlvZRS6UYooatFL8Aw";

        Assert.Equal(Hex(Secret, plain), ZoomWebhookVerifier.EncryptChallenge(Secret, plain));
        Assert.Equal(64, ZoomWebhookVerifier.EncryptChallenge(Secret, plain).Length);
    }
}
