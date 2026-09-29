using System.Net;
using FlowOS.Web.Geo;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #6506 — the tile proxy's behaviour around the outbound call and the coordinate validation that keeps
// an out-of-range z/x/y from ever reaching OSM. Same reasoning as PhotonGeoSuggestionProviderTests: a
// call count is the only thing that proves "never leaves the server", not the return value alone.
public sealed class OsmTileProviderTests
{
    private static readonly byte[] OnePixelPng = [0x89, 0x50, 0x4E, 0x47];

    private sealed class CountingHandler(HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Urls.Add(request.RequestUri!.OriginalString);
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new ByteArrayContent(OnePixelPng) { Headers = { ContentType = new("image/png") } }
            });
        }
    }

    private static OsmTileProvider Make(HttpMessageHandler handler) =>
        new(new HttpClient(handler), NullLogger<OsmTileProvider>.Instance);

    [Fact]
    public async Task ValidTile_FetchesFromOsm_AndReturnsItsBytes()
    {
        var handler = new CountingHandler();
        var provider = Make(handler);

        var result = await provider.FetchAsync(13, 4412, 2650, CancellationToken.None);

        Assert.Equal(1, handler.Calls);
        Assert.NotNull(result);
        Assert.Equal(OnePixelPng, result!.Value.Bytes);
        Assert.Equal("image/png", result.Value.ContentType);
        Assert.Contains("tile.openstreetmap.org/13/4412/2650.png", Assert.Single(handler.Urls));
    }

    // Out-of-range coordinates for the given zoom (x/y must be within [0, 2^z)) are a client bug, not a
    // query OSM should ever see — same "never leaves the server" shape as Photon's minimum-length guard.
    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(20, 0, 0)]
    [InlineData(3, -1, 0)]
    [InlineData(3, 0, -1)]
    [InlineData(3, 8, 0)] // 2^3 == 8, so x must be < 8
    [InlineData(3, 0, 8)]
    public async Task OutOfRangeTile_NeverReachesOsm(int z, int x, int y)
    {
        var handler = new CountingHandler();
        var provider = Make(handler);

        var result = await provider.FetchAsync(z, x, y, CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task UpstreamFailure_ReturnsNull_RatherThanThrowing()
    {
        var handler = new CountingHandler(HttpStatusCode.TooManyRequests);
        var provider = Make(handler);

        Assert.Null(await provider.FetchAsync(1, 0, 0, CancellationToken.None));
    }

    // A tile host that is unreachable must never be able to fail the request — a missing tile is a grey
    // square on the map, never a broken picker (same "an accelerator, never a gate" rule as suggestions).
    [Fact]
    public async Task UpstreamThrowing_ReturnsNull_RatherThanPropagating()
    {
        var provider = Make(new ThrowingHandler());

        Assert.Null(await provider.FetchAsync(1, 0, 0, CancellationToken.None));
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException("no route to host");
    }

    // Repeat requests for the SAME tile should keep landing on the SAME OSM subdomain (a/b/c) — round-
    // robining by request count instead would spread one tile's repeats across all three for no reason
    // and defeat any per-subdomain browser/CDN cache.
    [Fact]
    public async Task SameTileCoordinate_AlwaysRoutesToTheSameSubdomain()
    {
        var handler = new CountingHandler();
        var provider = Make(handler);

        await provider.FetchAsync(5, 10, 20, CancellationToken.None);
        await provider.FetchAsync(5, 10, 20, CancellationToken.None);

        Assert.Equal(2, handler.Calls);
        var subdomains = handler.Urls.Select(u => new Uri(u).Host).Distinct().ToList();
        Assert.Single(subdomains);
    }
}
