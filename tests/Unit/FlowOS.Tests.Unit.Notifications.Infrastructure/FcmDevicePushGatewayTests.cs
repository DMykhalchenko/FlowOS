// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.DevicePush;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Infrastructure;

// net11 3.7 (#11872) — the FCM gateway against a stand-in for Google: the key is generated here, nothing reaches the network, and the assertion the gateway signs is
// verified with the matching public key.
public sealed class FcmDevicePushGatewayTests : IDisposable
{
    private const string Project = "demo-project";
    private static readonly DevicePushPayload Payload = new("Title", "Body", "/me/feed", "tag-1");
    private static readonly DevicePushTarget Fcm = new(DevicePushTokenProvider.Fcm, "device-token");

    private readonly RSA _rsa = RSA.Create(2048);
    private readonly Clock _clock = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeGoogle _google = new();
    private readonly List<string> _files = [];

    public void Dispose()
    {
        _rsa.Dispose();
        foreach (var f in _files)
            File.Delete(f);
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeGoogle : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Seen { get; } = [];

        public Func<HttpRequestMessage, HttpResponseMessage> TokenAnswer { get; set; } = _ => Json(HttpStatusCode.OK, """{"access_token":"access-1","expires_in":3600}""");

        public Func<HttpRequestMessage, HttpResponseMessage> SendAnswer { get; set; } = _ => Json(HttpStatusCode.OK, """{"name":"projects/x/messages/1"}""");

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen.Add((request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
            return request.RequestUri!.Host == "oauth2.googleapis.com" ? TokenAnswer(request) : SendAnswer(request);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private string AccountJson(string? tokenUri = null) => JsonSerializer.Serialize(new Dictionary<string, string>
    {
        ["client_email"] = "svc@demo-project.iam.gserviceaccount.com",
        ["private_key"] = _rsa.ExportPkcs8PrivateKeyPem(),
        ["token_uri"] = tokenUri ?? "https://oauth2.googleapis.com/token",
    });

    private FcmDevicePushGateway Gateway(FcmOptions? options = null) => new(
        new HttpClient(_google), Options.Create(options ?? new FcmOptions { ProjectId = Project, ServiceAccountJson = AccountJson() }), _clock);

    [Fact]
    public async Task WithoutSettings_IsNotConfigured_AndSendsNothing()
    {
        var gateway = Gateway(new FcmOptions());

        Assert.False(gateway.IsConfigured);
        Assert.Equal(DevicePushOutcome.Retry, await gateway.SendAsync(Fcm, Payload, CancellationToken.None));
        Assert.Empty(_google.Seen);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"client_email":"a@b"}""")]
    public void AnIncompleteServiceAccount_IsNotConfigured(string json) =>
        Assert.False(Gateway(new FcmOptions { ProjectId = Project, ServiceAccountJson = json }).IsConfigured);

    [Fact]
    public void AProjectWithoutAKey_IsNotConfigured() =>
        Assert.False(Gateway(new FcmOptions { ProjectId = Project }).IsConfigured);

    [Fact]
    public async Task ASend_AsksGoogleForAnAssertionSignedWithTheKey_AndPostsTheMessageToTheProject()
    {
        var outcome = await Gateway().SendAsync(Fcm, Payload, CancellationToken.None);

        Assert.Equal(DevicePushOutcome.Sent, outcome);
        var (tokenRequest, form) = _google.Seen[0];
        Assert.Equal("https://oauth2.googleapis.com/token", tokenRequest.RequestUri!.ToString());
        var assertion = Uri.UnescapeDataString(form.Split('&').Single(p => p.StartsWith("assertion=", StringComparison.Ordinal))[10..]);
        var parts = assertion.Split('.');
        Assert.True(_rsa.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), FromBase64Url(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        using var claims = JsonDocument.Parse(FromBase64Url(parts[1]));
        Assert.Equal("svc@demo-project.iam.gserviceaccount.com", claims.RootElement.GetProperty("iss").GetString());
        Assert.Equal("https://www.googleapis.com/auth/firebase.messaging", claims.RootElement.GetProperty("scope").GetString());
        Assert.Equal("https://oauth2.googleapis.com/token", claims.RootElement.GetProperty("aud").GetString());
        Assert.Equal(_clock.Now.ToUnixTimeSeconds(), claims.RootElement.GetProperty("iat").GetInt64());

        var (send, body) = _google.Seen[1];
        Assert.Equal($"https://fcm.googleapis.com/v1/projects/{Project}/messages:send", send.RequestUri!.ToString());
        Assert.Equal("Bearer access-1", send.Headers.Authorization!.ToString());
        using var message = JsonDocument.Parse(body);
        var m = message.RootElement.GetProperty("message");
        Assert.Equal("device-token", m.GetProperty("token").GetString());
        Assert.Equal("Title", m.GetProperty("notification").GetProperty("title").GetString());
        Assert.Equal("/me/feed", m.GetProperty("data").GetProperty("url").GetString());
        Assert.Equal("tag-1", m.GetProperty("data").GetProperty("tag").GetString());
    }

    [Fact]
    public async Task TheFilesOwnTokenUri_IsIgnored()
    {
        var gateway = Gateway(new FcmOptions { ProjectId = Project, ServiceAccountJson = AccountJson("https://evil.example/token") });

        await gateway.SendAsync(Fcm, Payload, CancellationToken.None);

        Assert.All(_google.Seen, s => Assert.DoesNotContain("evil.example", s.Request.RequestUri!.Host));
    }

    [Fact]
    public async Task TheAccessToken_IsAskedForOnce_UntilItIsNearExpiry()
    {
        var gateway = Gateway();

        await gateway.SendAsync(Fcm, Payload, CancellationToken.None);
        await gateway.SendAsync(Fcm, Payload, CancellationToken.None);
        Assert.Equal(1, _google.Seen.Count(s => s.Request.RequestUri!.Host == "oauth2.googleapis.com"));

        _clock.Now += TimeSpan.FromMinutes(51);
        await gateway.SendAsync(Fcm, Payload, CancellationToken.None);
        Assert.Equal(2, _google.Seen.Count(s => s.Request.RequestUri!.Host == "oauth2.googleapis.com"));
    }

    [Theory]
    [InlineData(404, """{"error":{"code":404,"status":"NOT_FOUND","details":[{"@type":"type.googleapis.com/google.firebase.fcm.v1.FcmError","errorCode":"UNREGISTERED"}]}}""", DevicePushOutcome.TokenInvalid)]
    [InlineData(404, """{"error":{"code":404,"status":"UNREGISTERED"}}""", DevicePushOutcome.TokenInvalid)]
    [InlineData(403, """{"error":{"code":403,"status":"PERMISSION_DENIED","details":[{"errorCode":"SENDER_ID_MISMATCH"}]}}""", DevicePushOutcome.TokenInvalid)]
    [InlineData(400, """{"error":{"code":400,"status":"INVALID_ARGUMENT"}}""", DevicePushOutcome.Retry)]
    [InlineData(429, """{"error":{"code":429,"status":"RESOURCE_EXHAUSTED"}}""", DevicePushOutcome.Retry)]
    [InlineData(500, "oops", DevicePushOutcome.Retry)]
    public async Task WhatFcmSays_BecomesWhatTheSenderMustDo(int status, string body, DevicePushOutcome expected)
    {
        _google.SendAnswer = _ => Json((HttpStatusCode)status, body);

        Assert.Equal(expected, await Gateway().SendAsync(Fcm, Payload, CancellationToken.None));
    }

    [Fact]
    public async Task A401_MakesTheNextSendAskForANewAccessToken()
    {
        var gateway = Gateway();
        _google.SendAnswer = _ => Json(HttpStatusCode.Unauthorized, """{"error":{"code":401,"status":"UNAUTHENTICATED"}}""");

        Assert.Equal(DevicePushOutcome.Retry, await gateway.SendAsync(Fcm, Payload, CancellationToken.None));
        _google.SendAnswer = _ => Json(HttpStatusCode.OK, "{}");
        Assert.Equal(DevicePushOutcome.Sent, await gateway.SendAsync(Fcm, Payload, CancellationToken.None));

        Assert.Equal(2, _google.Seen.Count(s => s.Request.RequestUri!.Host == "oauth2.googleapis.com"));
    }

    [Fact]
    public async Task WhenGoogleRefusesTheAssertion_TheSendIsARetry_AndNothingIsPosted()
    {
        _google.TokenAnswer = _ => Json(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""");

        Assert.Equal(DevicePushOutcome.Retry, await Gateway().SendAsync(Fcm, Payload, CancellationToken.None));
        Assert.DoesNotContain(_google.Seen, s => s.Request.RequestUri!.Host == "fcm.googleapis.com");
    }

    [Fact]
    public async Task ARawApnsToken_IsNotThisGatewaysToSend_AndIsKept()
    {
        var outcome = await Gateway().SendAsync(new DevicePushTarget(DevicePushTokenProvider.Apns, "apns"), Payload, CancellationToken.None);

        Assert.Equal(DevicePushOutcome.Retry, outcome);
        Assert.Empty(_google.Seen);
    }

    [Fact]
    public async Task TheKeyCanComeFromAFile()
    {
        var path = Path.Combine(Path.GetTempPath(), "fcm-test-" + Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllTextAsync(path, AccountJson());
        _files.Add(path);

        var gateway = Gateway(new FcmOptions { ProjectId = Project, ServiceAccountPath = path });

        Assert.True(gateway.IsConfigured);
        Assert.Equal(DevicePushOutcome.Sent, await gateway.SendAsync(Fcm, Payload, CancellationToken.None));
    }

    [Fact]
    public void AMissingFile_IsNotConfigured() =>
        Assert.False(Gateway(new FcmOptions { ProjectId = Project, ServiceAccountPath = Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid().ToString("N")) }).IsConfigured);

    [Fact]
    public void TheOptions_NeverPrintTheKey() =>
        Assert.DoesNotContain("PRIVATE", new FcmOptions { ServiceAccountJson = "-----BEGIN PRIVATE KEY-----" }.ToString(), StringComparison.Ordinal);

    private static byte[] FromBase64Url(string value)
    {
        var s = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s + new string('=', (4 - s.Length % 4) % 4));
    }
}
