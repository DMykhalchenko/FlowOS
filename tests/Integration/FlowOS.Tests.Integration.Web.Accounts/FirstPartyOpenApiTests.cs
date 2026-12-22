// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #11867 — the OpenAPI description of the first-party API is a file next to the endpoints (not served), and it cannot drift: every /connect and /api/me route the host maps is in it,
// and every operation in it is a route the host maps.
[Trait("Category", "RequiresContainer")]
public sealed class FirstPartyOpenApiTests
{
    // The other /connect/* routes of the host are the integrations' OAuth callbacks and are not this API.
    private static readonly HashSet<string> FirstPartyConnect = ["/connect/authorize", "/connect/token", "/connect/revoke"];

    [Fact]
    public async Task TheDocumentDescribesExactlyTheRoutesTheHostMaps()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var mapped = factory.Services.GetServices<EndpointDataSource>().SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText is { } t && (FirstPartyConnect.Contains(t) || t.StartsWith("/api/me", StringComparison.Ordinal)))
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(m => $"{m} {Normalize(e.RoutePattern.RawText!)}"))
            .ToHashSet(StringComparer.Ordinal);

        var path = Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web", "FirstParty", "first-party-api.openapi.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        Assert.StartsWith("3.2", document.RootElement.GetProperty("openapi").GetString());
        var described = document.RootElement.GetProperty("paths").EnumerateObject()
            .SelectMany(p => p.Value.EnumerateObject().Select(o => $"{o.Name.ToUpperInvariant()} {p.Name}"))
            .ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(mapped);
        Assert.Equal(mapped.Order(StringComparer.Ordinal).ToList(), described.Order(StringComparer.Ordinal).ToList());
    }

    private static string Normalize(string pattern) => Regex.Replace(pattern, @"\{(\w+):\w+\}", "{$1}", RegexOptions.None, TimeSpan.FromSeconds(2));

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
