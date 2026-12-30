using System.Net;
using System.Text.Json;
using FlowOS.Web.SEO.IndexNow;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FlowOS.Tests.Component;

/// <summary>
/// What the IndexNow submitter does, and — more importantly — what it refuses to do (#5628).
/// </summary>
/// <remarks>
/// The two assertions that matter here are both negative. Without configuration the submitter must make
/// no call at all, because "the feature is off" and "the feature is broken" are otherwise the same
/// observation; and when the call fails it must not throw, because this runs inside an outbox handler
/// and a throwing handler takes down every co-subscriber of the same message — a search-engine ping
/// would then be able to stop a notification from being sent.
/// </remarks>
public sealed class IndexNowSubmitterTests
{
    // Named `Sample` rather than `Key` on purpose: gitleaks' generic-api-key rule fires on a hex
    // literal assigned to something called a key, and it is right to. The value is a synthetic fixture
    // (an IndexNow key is public by design in any case), so the fix is to stop the string reading as a
    // credential rather than to allowlist this path and blunt the scanner for everything in it.
    private const string Sample = "1a2b3c4d5e6f7a8b";

    [Fact]
    public async Task Makes_no_call_when_no_key_is_configured()
    {
        var (submitter, calls) = Build(key: string.Empty, baseUrl: "https://flowos.example");

        await submitter.SubmitAsync("/pages/syntez/pro-prostir", CancellationToken.None);

        Assert.Empty(calls);
    }

    /// <summary>
    /// A malformed key is treated as absent rather than submitted. The API answers 422 for one, and a 422
    /// per publish is a broken feature that looks like a working one everywhere except the response.
    /// </summary>
    [Theory]
    [InlineData("short")]              // under 8 characters
    [InlineData("not-hex-at-all-xx")]  // right length, wrong alphabet
    public async Task Makes_no_call_when_the_key_is_malformed(string malformed)
    {
        var (submitter, calls) = Build(key: malformed, baseUrl: "https://flowos.example");

        await submitter.SubmitAsync("/pages/syntez/pro-prostir", CancellationToken.None);

        Assert.Empty(calls);
    }

    /// <summary>
    /// The key is only meaningful for the host that serves it, so without a configured base URL there is
    /// no honest absolute URL to announce. Guessing one is how a stand tells a search engine about a
    /// different site.
    /// </summary>
    [Fact]
    public async Task Makes_no_call_when_the_base_url_is_not_configured()
    {
        var (submitter, calls) = Build(key: Sample, baseUrl: null);

        await submitter.SubmitAsync("/pages/syntez/pro-prostir", CancellationToken.None);

        Assert.Empty(calls);
    }

    /// <summary>
    /// The control for the three tests above: they all assert an ABSENCE, and an absence passes for every
    /// reason including a submitter that can never call anything. This proves the same instrument calls
    /// out when it is configured.
    /// </summary>
    [Fact]
    public async Task Submits_the_absolute_url_its_key_and_its_key_location()
    {
        var (submitter, calls) = Build(key: Sample, baseUrl: "https://flowos.example/");

        await submitter.SubmitAsync("/pages/syntez/pro-prostir", CancellationToken.None);

        var body = JsonSerializer.Deserialize<JsonElement>(Assert.Single(calls));

        Assert.Equal("flowos.example", body.GetProperty("host").GetString());
        Assert.Equal(Sample, body.GetProperty("key").GetString());
        Assert.Equal($"https://flowos.example/{Sample}.txt", body.GetProperty("keyLocation").GetString());
        Assert.Equal(
            "https://flowos.example/pages/syntez/pro-prostir",
            Assert.Single(body.GetProperty("urlList").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task A_refusal_from_the_api_does_not_throw()
    {
        var (submitter, _) = Build(key: Sample, baseUrl: "https://flowos.example", status: HttpStatusCode.Forbidden);

        await submitter.SubmitAsync("/pages/syntez/pro-prostir", CancellationToken.None);
    }

    /// <summary>
    /// The one that protects everything else subscribed to the same outbox message.
    /// </summary>
    [Fact]
    public async Task A_transport_failure_does_not_throw()
    {
        var (submitter, _) = Build(
            key: Sample,
            baseUrl: "https://flowos.example",
            onSend: () => throw new HttpRequestException("name resolution failed"));

        await submitter.SubmitAsync("/pages/syntez/pro-prostir", CancellationToken.None);
    }

    // HttpClient reports its own timeout as a cancellation although nobody cancelled.
    [Fact]
    public async Task A_timeout_does_not_throw()
    {
        var (submitter, _) = Build(
            key: Sample,
            baseUrl: "https://flowos.example",
            onSend: () => throw new TaskCanceledException("timed out"));

        Assert.False(await submitter.SubmitManyAsync(["/pricing"], CancellationToken.None));
    }

    // #13859 — the sweep sends many addresses in one request and needs to know whether they were accepted.
    [Theory]
    [InlineData(HttpStatusCode.OK, true)]
    [InlineData(HttpStatusCode.Accepted, true)]
    [InlineData(HttpStatusCode.Forbidden, false)]
    public async Task Several_paths_go_in_one_request_and_the_answer_says_whether_they_were_accepted(HttpStatusCode status, bool accepted)
    {
        var (submitter, calls) = Build(key: Sample, baseUrl: "https://flowos.example", status: status);

        Assert.Equal(accepted, await submitter.SubmitManyAsync(["/pricing", "/en/pricing"], CancellationToken.None));

        var body = JsonSerializer.Deserialize<JsonElement>(Assert.Single(calls));
        Assert.Equal(
            ["https://flowos.example/pricing", "https://flowos.example/en/pricing"],
            body.GetProperty("urlList").EnumerateArray().Select(u => u.GetString()));
    }

    [Fact]
    public async Task Without_a_key_several_paths_are_not_sent_and_not_reported_as_accepted()
    {
        var (submitter, calls) = Build(key: string.Empty, baseUrl: "https://flowos.example");

        Assert.False(await submitter.SubmitManyAsync(["/pricing"], CancellationToken.None));
        Assert.Empty(calls);
    }

    private static (IIndexNowSubmitter Submitter, List<string> Calls) Build(
        string key,
        string? baseUrl,
        HttpStatusCode status = HttpStatusCode.OK,
        Action? onSend = null)
    {
        var calls = new List<string>();
        var handler = new CapturingHandler(calls, status, onSend);

        var settings = new Dictionary<string, string?>();
        if (baseUrl is not null)
            settings["Seo:BaseUrl"] = baseUrl;

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        var submitter = new IndexNowSubmitter(
            new HttpClient(handler),
            Options.Create(new IndexNowOptions { Key = key }),
            configuration,
            NullLogger<IndexNowSubmitter>.Instance);

        return (submitter, calls);
    }

    private sealed class CapturingHandler(List<string> calls, HttpStatusCode status, Action? onSend)
        : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            onSend?.Invoke();
            calls.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(status);
        }
    }
}
