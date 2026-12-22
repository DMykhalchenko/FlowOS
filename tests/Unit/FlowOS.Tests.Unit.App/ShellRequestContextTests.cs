// SPDX-License-Identifier: Apache-2.0
using Xunit;
using FlowOS.App.PlatformServices;
using FlowOS.Web.PlatformServices;

namespace FlowOS.Tests.Unit.App;

public sealed class ShellRequestContextTests
{
    private static ShellRequestContext Create() => new(new ShellCookieJar(new MapStore(), TimeProvider.System));

    [Fact]
    public void TheShellHasNoRequest()
    {
        var context = Create();

        Assert.False(context.HasRequest);
        Assert.False(context.IsAuthenticated);
        Assert.Equal(CancellationToken.None, context.RequestAborted);
        Assert.Null(context.ClientIp);
        Assert.Null(context.GetHeader("User-Agent"));
        Assert.Null(context.GetQuery("group"));
    }

    [Fact]
    public void AValueWrittenThroughTheStorage_ReadsBackAsACookie()
    {
        var context = Create();

        Assert.True(context.TrySet("flow.intent", "teacher", new ClientCookieOptions("/", TimeSpan.FromHours(1))));

        Assert.Equal("teacher", context.GetCookie("flow.intent"));
        Assert.True(context.HasCookieWithPrefix("flow."));
    }

    [Fact]
    public void ARemovedValue_ReadsAsAbsent()
    {
        var context = Create();
        context.TrySet("flow.intent", "teacher", new ClientCookieOptions("/"));

        Assert.True(context.TryRemove("flow.intent", "/"));

        Assert.Null(context.GetCookie("flow.intent"));
        Assert.False(context.HasCookieWithPrefix("flow."));
    }

    private sealed class MapStore : IShellKeyValueStore
    {
        private readonly Dictionary<string, string> _values = [];

        public string? Get(string key) => _values.GetValueOrDefault(key);

        public void Set(string key, string value) => _values[key] = value;

        public void Remove(string key) => _values.Remove(key);
    }
}
