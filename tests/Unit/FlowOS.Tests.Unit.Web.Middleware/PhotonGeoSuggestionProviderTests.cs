using System.Net;
using FlowOS.Web.Geo;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #3537 — the proxy's behaviour around the outbound call. Each of these is a DoD line that a reader
// cannot confirm from the code alone: "served from cache rather than re-sent upstream" is a claim about
// how many requests LEAVE, and only counting them proves it.
public sealed class PhotonGeoSuggestionProviderTests
{
    private const string OneFeature = """
    {"features":[{"geometry":{"type":"Point","coordinates":[30.50806,50.4727921]},
      "properties":{"street":"Юрківська вулиця","housenumber":"28","locality":"Плоське","city":"Київ"}}]}
    """;

    private sealed class CountingHandler(HttpStatusCode status = HttpStatusCode.OK, string body = OneFeature)
        : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            // OriginalString, NOT ToString(): Uri.ToString() renders the DECODED form, so an
            // assertion about escaping read through it fails on correctly escaped input — the
            // measurement lies, not the code. OriginalString is what was actually built.
            Urls.Add(request.RequestUri!.OriginalString);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }

    private static PhotonGeoSuggestionProvider Make(HttpMessageHandler handler) =>
        new(new HttpClient(handler),
            new GeoSuggestionCache(),
            new ConfigurationBuilder().AddInMemoryCollection([]).Build(),
            NullLogger<PhotonGeoSuggestionProvider>.Instance);

    // DoD 3. Every keystroke past the third produces a query, and the same streets recur across a
    // studio's staff — so a repeat that still left the building would disclose the same address twice
    // and spend a fair-use allowance we are now responsible for.
    [Fact]
    public async Task RepeatedIdenticalQuery_IsServedFromCache_AndNotResentUpstream()
    {
        var handler = new CountingHandler();
        var provider = Make(handler);

        var first = await provider.SuggestAsync("Юрківська", CancellationToken.None);
        var second = await provider.SuggestAsync("Юрківська", CancellationToken.None);

        Assert.Equal(1, handler.Calls);
        Assert.Equal(first.Count, second.Count);
        Assert.Equal("Київ", Assert.Single(second).Locality);
    }

    // Case and surrounding whitespace do not change what the upstream would answer, so they must not
    // create a second cache entry — which would mean a second disclosure of the same address.
    [Fact]
    public async Task CacheKey_IgnoresCaseAndSurroundingWhitespace()
    {
        var handler = new CountingHandler();
        var provider = Make(handler);

        await provider.SuggestAsync("Юрківська", CancellationToken.None);
        await provider.SuggestAsync("  юрківська  ", CancellationToken.None);

        Assert.Equal(1, handler.Calls);
    }

    // The floor exists so a single typed character does not send anything anywhere. Asserting the CALL
    // COUNT rather than the empty result is the point: an empty list would also come back from a query
    // that was sent and matched nothing.
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Юр")]
    public async Task QueriesBelowTheMinimumLength_NeverLeaveTheServer(string query)
    {
        var handler = new CountingHandler();
        var provider = Make(handler);

        Assert.Empty(await provider.SuggestAsync(query, CancellationToken.None));
        Assert.Equal(0, handler.Calls);
    }

    // An upstream failure must be indistinguishable to the OWNER (the field still saves what was typed)
    // and must NOT be cached — caching a rate-limit response would turn a transient 429 into a six-hour
    // outage, which is the failure mode #3534 describes one level up.
    [Fact]
    public async Task UpstreamFailure_ReturnsEmpty_AndIsNotCached()
    {
        var handler = new CountingHandler(HttpStatusCode.TooManyRequests, "");
        var provider = Make(handler);

        Assert.Empty(await provider.SuggestAsync("Юрківська", CancellationToken.None));
        Assert.Empty(await provider.SuggestAsync("Юрківська", CancellationToken.None));

        Assert.Equal(2, handler.Calls);
    }

    // A geocoder that is unreachable must never be able to fail the request — the menu is an accelerator
    // over a plain line-field, not a dependency of saving.
    [Fact]
    public async Task UpstreamThrowing_ReturnsEmpty_RatherThanPropagating()
    {
        var provider = Make(new ThrowingHandler());

        Assert.Empty(await provider.SuggestAsync("Юрківська", CancellationToken.None));
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException("no route to host");
    }

    // Caught in review: without the upstream in the cache key, switching Geo:Photon:BaseUrl would keep
    // serving the OLD instance's answers for up to six hours — a config change that looks applied and is
    // not. Two providers sharing one cache instance must not see each other's entries.
    [Fact]
    public async Task ChangingTheUpstream_DoesNotServeThePreviousInstancesCachedAnswer()
    {
        var cache = new GeoSuggestionCache();
        var publicHandler = new CountingHandler();
        var selfHostedHandler = new CountingHandler();

        var config = (string baseUrl) => new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Geo:Photon:BaseUrl"] = baseUrl })
            .Build();

        var viaPublic = new PhotonGeoSuggestionProvider(
            new HttpClient(publicHandler), cache, config("https://photon.komoot.io"),
            NullLogger<PhotonGeoSuggestionProvider>.Instance);
        var viaSelfHosted = new PhotonGeoSuggestionProvider(
            new HttpClient(selfHostedHandler), cache, config("https://geo.flowos.org"),
            NullLogger<PhotonGeoSuggestionProvider>.Instance);

        await viaPublic.SuggestAsync("Юрківська", CancellationToken.None);
        await viaSelfHosted.SuggestAsync("Юрківська", CancellationToken.None);

        // Each upstream was actually asked; the second did not read the first's entry.
        Assert.Equal(1, publicHandler.Calls);
        Assert.Equal(1, selfHostedHandler.Calls);
    }

    // The configured base URL is honoured, so moving to a self-hosted Photon stays a config change.
    [Fact]
    public async Task ConfiguredBaseUrl_IsUsed_AndTheQueryIsEscaped()
    {
        var handler = new CountingHandler();
        var provider = new PhotonGeoSuggestionProvider(
            new HttpClient(handler),
            new GeoSuggestionCache(),
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Geo:Photon:BaseUrl"] = "https://geo.flowos.org/photon/" })
                .Build(),
            NullLogger<PhotonGeoSuggestionProvider>.Instance);

        await provider.SuggestAsync("вул. Хрещатик", CancellationToken.None);

        var url = Assert.Single(handler.Urls);
        Assert.StartsWith("https://geo.flowos.org/photon/api?q=", url);
        // The space and the dot must travel escaped — an unescaped query is how a two-word address
        // silently becomes a different request.
        Assert.DoesNotContain(" ", url);
        Assert.Contains("%20", url);
    }
}
