// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Web.Account;
using FlowOS.Web.Analytics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FlowOS.Tests.Component;

// #11962 — conversions counted from the server for a visitor who consented (GA4 Measurement Protocol). Nothing about a visitor who
// did not consent leaves the server, and a conversion counts once: from the server, or by the browser marker, never both.
public sealed class ServerConversionsTests
{
    private const string MeasurementId = "G-SC3HPLQF37";
    private const string Consented = "%7B%22essential%22%3Atrue%2C%22analytics%22%3Atrue%2C%22marketing%22%3Afalse%2C%22decided%22%3Atrue%2C%22v%22%3A1%7D";
    private const string Refused = "%7B%22essential%22%3Atrue%2C%22analytics%22%3Afalse%2C%22marketing%22%3Afalse%2C%22decided%22%3Atrue%2C%22v%22%3A1%7D";

    [Theory]
    [InlineData("GA1.1.1234567890.1700000000", "1234567890.1700000000")]
    [InlineData("GA1.2.987.654", "987.654")]
    [InlineData("", null)]
    [InlineData("not-a-ga-cookie", null)]
    [InlineData("GA1.1.abc.1700000000", null)]
    public void TheClientId_IsTheLastTwoFieldsOfTheGaCookie(string cookie, string? expected) =>
        Assert.Equal(expected, Ga4Visitor.ClientIdOf(cookie));

    [Theory]
    [InlineData("GS1.1.1700000000.3.1.1700000100.0.0.0", "1700000000")]
    [InlineData("GS2.1.s1700000000$o3$g1$t1700000100$j60$l0$h0", "1700000000")]
    [InlineData("GS2.1", null)]
    [InlineData(null, null)]
    public void TheSessionId_IsReadFromBothCookieFormats(string? cookie, string? expected) =>
        Assert.Equal(expected, Ga4Visitor.SessionIdOf(cookie));

    [Fact]
    public void AVisitor_IsReadOnlyWithAnalyticsConsent_AndAGaCookie()
    {
        var consented = Ga4Visitor.Read(Cookies(("flowos-consent", Consented), ("_ga", "GA1.1.11.22"), ("_ga_SC3HPLQF37", "GS1.1.1700000000.1.1.0.0.0.0")), MeasurementId);
        Assert.Equal(new Ga4Visitor("11.22", "1700000000", AdConsent: false), consented);

        Assert.Null(Ga4Visitor.Read(Cookies(("flowos-consent", Refused), ("_ga", "GA1.1.11.22")), MeasurementId));
        Assert.Null(Ga4Visitor.Read(Cookies(("_ga", "GA1.1.11.22")), MeasurementId));
        Assert.Null(Ga4Visitor.Read(Cookies(("flowos-consent", Consented)), MeasurementId));
    }

    [Fact]
    public void TryCount_QueuesOnlyWhenConfigured_AndTheVisitorConsented()
    {
        var queue = new RecordingDeferredWork();
        var configured = new ServerConversions(Options.Create(new Ga4Options { MeasurementId = MeasurementId, ApiSecret = "s" }), queue);
        var unconfigured = new ServerConversions(Options.Create(new Ga4Options { MeasurementId = MeasurementId }), queue);

        Assert.True(configured.TryCount(Http(("flowos-consent", Consented), ("_ga", "GA1.1.11.22")), "signup_complete"));
        Assert.False(configured.TryCount(Http(("flowos-consent", Refused), ("_ga", "GA1.1.11.22")), "signup_complete"));
        Assert.False(unconfigured.TryCount(Http(("flowos-consent", Consented), ("_ga", "GA1.1.11.22")), "signup_complete"));

        Assert.Equal(["ga4:signup_complete"], queue.Names);
    }

    [Fact]
    public void ANewAccount_CountedByTheServer_LandsWithoutTheBrowserMarker()
    {
        var counted = SignupCompleteEvent.ForNewAccount(Http(new FixedConversions(true)), "/me/feed", null);
        var notCounted = SignupCompleteEvent.ForNewAccount(Http(new FixedConversions(false)), "/me/feed", null);

        Assert.Equal("/me/feed", counted);
        Assert.Equal("/me/feed?fos_evt=signup_complete", notCounted);
    }

    [Fact]
    public async Task TheSender_PostsOneEvent_WithTheSessionAndTheAdConsent_AndTheSecretOnlyInTheQuery()
    {
        var handler = new RecordingHandler();
        var worker = new Ga4ConversionSender(
            new FixedClients(new HttpClient(handler)),
            Options.Create(new Ga4Options { MeasurementId = MeasurementId, ApiSecret = "secret-value", Endpoint = "https://ga.test/mp/collect" }),
            NullLogger<Ga4ConversionSender>.Instance);

        await worker.SendAsync(
            new Ga4Conversion(new Ga4Visitor("11.22", "1700000000", AdConsent: true), "generate_lead", new Dictionary<string, string> { ["source"] = "conversion_form" }),
            CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://ga.test/mp/collect?measurement_id=G-SC3HPLQF37&api_secret=secret-value", request.Url);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal("11.22", body.RootElement.GetProperty("client_id").GetString());
        Assert.Equal("GRANTED", body.RootElement.GetProperty("consent").GetProperty("ad_user_data").GetString());
        var evt = Assert.Single(body.RootElement.GetProperty("events").EnumerateArray());
        Assert.Equal("generate_lead", evt.GetProperty("name").GetString());
        Assert.Equal("1700000000", evt.GetProperty("params").GetProperty("session_id").GetString());
        Assert.Equal("conversion_form", evt.GetProperty("params").GetProperty("source").GetString());
        Assert.DoesNotContain("secret-value", request.Body, StringComparison.Ordinal);
    }

    private static IRequestCookieCollection Cookies(params (string Name, string Value)[] cookies) =>
        Http(cookies).Request.Cookies;

    private static DefaultHttpContext Http(params (string Name, string Value)[] cookies)
    {
        var http = new DefaultHttpContext();
        http.Request.Headers.Cookie = string.Join("; ", cookies.Select(c => $"{c.Name}={c.Value}"));
        return http;
    }

    private static DefaultHttpContext Http(IServerConversions conversions) =>
        new() { RequestServices = new ServiceCollection().AddSingleton(conversions).BuildServiceProvider() };

    private sealed class FixedConversions(bool answer) : IServerConversions
    {
        public bool TryCount(HttpContext http, string name, IReadOnlyDictionary<string, string>? parameters = null) => answer;
    }

    private sealed class RecordingDeferredWork : IDeferredWork
    {
        public List<string> Names { get; } = [];

        public void Enqueue(string name, Func<IServiceProvider, CancellationToken, Task> work) => Names.Add(name);
    }

    private sealed class FixedClients(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<(string Url, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.ToString(), await request.Content!.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }
}
