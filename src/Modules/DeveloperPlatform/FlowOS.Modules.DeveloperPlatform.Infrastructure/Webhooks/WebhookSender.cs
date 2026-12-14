// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Net;
using FlowOS.Modules.DeveloperPlatform.Application.Webhooks;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Webhooks;

public sealed class WebhookSender(HttpClient http, IOptions<WebhookSigningOptions> options, TimeProvider time) : IWebhookSender
{
    // shortcut: one secret generation per (studio, app); a column on the installation when a single pair must be rotated.
    private const int Generation = 1;

    public bool IsConfigured => MasterKey() is not null;

    public async Task<string?> SendAsync(WebhookRequest request, CancellationToken cancellationToken)
    {
        var key = MasterKey() ?? throw new InvalidOperationException("developer_platform.webhook_key_missing");
        var timestamp = time.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        using var message = new HttpRequestMessage(HttpMethod.Post, request.Url)
        {
            Content = new StringContent(request.Body, Encoding.UTF8, "application/json"),
        };
        message.Headers.Add("X-FlowOS-Key-Id", options.Value.ActiveKeyId);
        message.Headers.Add("X-FlowOS-Generation", Generation.ToString(CultureInfo.InvariantCulture));
        message.Headers.Add("X-FlowOS-Timestamp", timestamp);
        message.Headers.Add("X-FlowOS-Signature", "v1=" + Sign(Secret(key, request.TenantId, request.AppId), timestamp, request.Body));

        try
        {
            using var response = await http
                .SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            return response.IsSuccessStatusCode ? null : $"http_{(int)response.StatusCode}";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return ex is TaskCanceledException ? "timeout" : "connection_failed";
        }
    }

    public static byte[] Secret(byte[] masterKey, TenantId tenantId, AppRegistrationId appId) =>
        HKDF.DeriveKey(
            HashAlgorithmName.SHA256, masterKey, 32, "flowos-webhook-v1"u8.ToArray(),
            Encoding.UTF8.GetBytes($"{tenantId.Value:N}|{appId.Value:N}|{Generation}"));

    public static string Sign(byte[] secret, string timestamp, string body) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes($"{timestamp}.{body}")));

    private byte[]? MasterKey() =>
        options.Value is { ActiveKeyId: { Length: > 0 } id } value && value.Keys.TryGetValue(id, out var base64)
        && Convert.TryFromBase64String(base64, new byte[base64.Length], out var length) && length >= 32
            ? Convert.FromBase64String(base64)
            : null;
}
