// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Embed;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #7251, ADR-0024 — the two scripts a studio's page loads from FlowOS. The config script answers "is there
// a widget, and in which colour" for ANY caller, so it must say one thing for every reason there is none;
// and it echoes a caller-chosen slug into JavaScript, so what it echoes must not be able to end the script.
public sealed class BookingDoorEndpointsTests
{
    private readonly IEmbedFrameAncestors _studios = Substitute.For<IEmbedFrameAncestors>();

    private async Task<(string Body, HttpResponse Response)> GetAsync(string? studio)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
        };
        context.Response.Body = new MemoryStream();

        var result = await BookingDoorEndpoints.HandleAsync(context, _studios, studio, CancellationToken.None);
        await result.ExecuteAsync(context);

        context.Response.Body.Position = 0;
        return (await new StreamReader(context.Response.Body).ReadToEndAsync(), context.Response);
    }

    [Fact]
    public async Task AStudioWithAWidget_GetsItsColourAndInk_InAShortCachedScript()
    {
        _studios.DescribeAsync("sintez", Arg.Any<CancellationToken>())
            .Returns(new EmbedStudio(["https://studio.example"], "#c08a7a", "#181712"));

        var (body, response) = await GetAsync("Sintez");

        Assert.Contains("r(\"sintez\",{\"available\":true,\"fill\":\"#c08a7a\",\"ink\":\"#181712\"})", body);
        Assert.StartsWith("text/javascript", response.ContentType);
        Assert.Equal("public, max-age=60", response.Headers.CacheControl.ToString());
        // The declared sites are for the response header of the frame — never handed to a page.
        Assert.DoesNotContain("studio.example", body);
    }

    // Unknown studio, not on Pro, no site declared, the feature dark — the resolver says null for all of
    // them, and the script says one thing.
    [Theory]
    [InlineData("no-such-studio")]
    [InlineData("")]
    [InlineData(null)]
    public async Task EveryReasonThereIsNoWidget_IsTheSameAnswer(string? studio)
    {
        var (body, _) = await GetAsync(studio);

        Assert.Contains("{\"available\":false}", body);
        Assert.DoesNotContain("fill", body);
    }

    [Theory]
    [InlineData("\";alert(1);//")]
    [InlineData("</script><script>alert(1)</script>")]
    [InlineData("a b")]
    [InlineData("../s/sintez")]
    [InlineData("-leading-dash")]
    public async Task ASlugThatIsNotASlug_IsNeverLookedUp_AndCannotBreakOutOfTheScript(string studio)
    {
        var (body, _) = await GetAsync(studio);

        await _studios.DidNotReceive().DescribeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.Contains("{\"available\":false}", body);
        Assert.DoesNotContain("</script", body, StringComparison.OrdinalIgnoreCase);
        // The echoed slug is one JSON string: every quote and angle bracket inside it is escaped.
        var echoed = body[(body.IndexOf("r(", StringComparison.Ordinal) + 2)..body.LastIndexOf(",{", StringComparison.Ordinal)];
        Assert.Equal(studio.Trim().ToLowerInvariant(), System.Text.Json.JsonSerializer.Deserialize<string>(echoed));
        Assert.DoesNotContain('<', echoed);
    }

    // ADR-0024 §7 — neither script may ever post to '*', and the loader must check both the origin and the
    // source window of every message it accepts. A text guard, because there is no JavaScript test runner in
    // this repo: the behaviour itself is exercised by probe-7251-loader.js against a live cross-site frame.
    [Fact]
    public void NeitherScript_PostsToAWildcardOrigin_AndTheLoaderChecksOriginAndSource()
    {
        var root = FindRepoRoot();
        var loader = File.ReadAllText(Path.Combine(root, "src/Web/FlowOS.Web/wwwroot/embed/v1/booking-door.js"));
        var frame = File.ReadAllText(Path.Combine(root, "src/Web/FlowOS.Web/wwwroot/js/embed-frame.js"));

        Assert.DoesNotContain("postMessage", loader);
        Assert.Contains("event.origin !== ORIGIN || event.source !== frame.contentWindow", loader);
        Assert.Contains("window.parent.postMessage(message, origin)", frame);
        Assert.DoesNotContain("'*'", frame.Replace("Never '*'", string.Empty));
        Assert.DoesNotContain("\"*\"", frame);
        // The size the task asks to be stated against the 20–30 KB note, held as a ceiling.
        // #7257 — the visitor's zone travels with the frame, read from the browser and from nowhere else.
        Assert.Contains("var zone = window.Intl && Intl.DateTimeFormat().resolvedOptions().timeZone;", loader, StringComparison.Ordinal);
        Assert.Contains("if (zone) params.set('tz', zone);", loader, StringComparison.Ordinal);
        Assert.InRange(new FileInfo(Path.Combine(root, "src/Web/FlowOS.Web/wwwroot/embed/v1/booking-door.js")).Length, 1, 20 * 1024);
    }

    // #7636 — a discipline is «Aerial Yoga» and a hall may be in Cyrillic: the loader trims and cuts the value and the server judges it. A character
    // class here once dropped such a value, and the button then listed the whole schedule (found in review of PR 12761).
    [Fact]
    public void TheLoader_PassesAFilterValueOnAsItIs_TrimmedAndCut_AndNeverJudgesItsCharacters()
    {
        var loader = File.ReadAllText(Path.Combine(FindRepoRoot(), "src/Web/FlowOS.Web/wwwroot/embed/v1/booking-door.js"));

        Assert.Contains("return (element.getAttribute(name) || '').trim().slice(0, 64);", loader, StringComparison.Ordinal);
        Assert.DoesNotContain("A-Za-z0-9", loader, StringComparison.Ordinal);
        Assert.Contains("if (value) params.set(name, value);", loader, StringComparison.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
