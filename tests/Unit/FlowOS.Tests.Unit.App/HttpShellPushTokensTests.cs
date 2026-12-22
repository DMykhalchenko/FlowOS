// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text;
using System.Text.Json;
using FlowOS.App.Auth;
using FlowOS.ClientHttp;
using Xunit;

namespace FlowOS.Tests.Unit.App;

// net11 3.7 (#11872) — the two calls of PUT and DELETE /api/me/push-token, as the OpenAPI document of the first-party API describes them.
public sealed class HttpShellPushTokensTests
{
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Path, string Body)> Seen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen.Add((request.Method, request.RequestUri!.AbsolutePath, request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
            return respond(request);
        }
    }

    private static HttpShellPushTokens Build(Handler handler) => new(new HttpClient(handler) { BaseAddress = new Uri("https://flowos.in.ua") });

    [Fact]
    public async Task Put_SendsTheProviderAndTheToken()
    {
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.NoContent));

        await Build(handler).PutAsync("fcm", "abc", CancellationToken.None);

        var (method, path, body) = Assert.Single(handler.Seen);
        Assert.Equal(HttpMethod.Put, method);
        Assert.Equal("/api/me/push-token", path);
        using var json = JsonDocument.Parse(body);
        Assert.Equal("fcm", json.RootElement.GetProperty("provider").GetString());
        Assert.Equal("abc", json.RootElement.GetProperty("token").GetString());
    }

    [Fact]
    public async Task Delete_CallsTheSameRoute()
    {
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.NoContent));

        await Build(handler).DeleteAsync(CancellationToken.None);

        var (method, path, _) = Assert.Single(handler.Seen);
        Assert.Equal(HttpMethod.Delete, method);
        Assert.Equal("/api/me/push-token", path);
    }

    [Fact]
    public async Task ARefusal_BecomesAnApiException_WhoseMessageCarriesNoToken()
    {
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("""{"error":"invalid_request"}""", Encoding.UTF8, "application/json"),
        });

        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => Build(handler).PutAsync("fcm", "secret-token", CancellationToken.None));

        Assert.DoesNotContain("secret-token", thrown.ToString(), StringComparison.Ordinal);
    }
}
