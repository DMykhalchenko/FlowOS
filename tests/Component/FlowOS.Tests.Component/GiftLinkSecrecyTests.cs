// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using FlowOS.Web.Account;
using FlowOS.Web.Analytics;
using FlowOS.Web.Memberships;
using FlowOS.Web.Observability;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;
using Serilog.Extensions.Logging;
using Xunit;

namespace FlowOS.Tests.Component;

// #11551 — a gift's link is its credential: whoever reads it out of a log, a trace or an analytics tag can activate the gift.
public sealed class GiftLinkSecrecyTests
{
    private const string Code = "Ab3_efgh-j0123456789AB";

    // The lines are ASP.NET Core's, produced as the host produces them: the request line through MEL, the path again on every line through the request scope.
    private static string Render(string path, bool redact)
    {
        var events = new List<LogEvent>();
        var configuration = new LoggerConfiguration().WriteTo.Sink(new CollectingSink(events));
        if (redact)
            configuration = configuration.Enrich.With<SecretPathRedactionEnricher>();

        using var serilog = configuration.CreateLogger();
        using var factory = new SerilogLoggerFactory(serilog);
        var logger = factory.CreateLogger("Microsoft.AspNetCore.Hosting.Diagnostics");
        using (logger.BeginScope(new List<KeyValuePair<string, object>> { new("RequestPath", path) }))
        {
            logger.LogInformation("Request starting {Method} {Path}", "GET", new Microsoft.AspNetCore.Http.PathString(path));
        }

        var line = Assert.Single(events);
        return line.RenderMessage() + " " + string.Join(" ", line.Properties.Values.Select(v => v.ToString()));
    }

    [Fact]
    public void ARequestForAGift_IsLoggedWithoutItsCode()
    {
        Assert.Contains(Code, Render($"/gift/{Code}", redact: false));

        var rendered = Render($"/gift/{Code}", redact: true);

        Assert.DoesNotContain(Code, rendered);
        Assert.Contains("/gift/***", rendered);
    }

    [Theory]
    [InlineData("/gift/" + Code, "/gift/***")]
    [InlineData("/GIFT/" + Code, "/GIFT/***")]
    [InlineData("/api/me/gift/" + Code, "/api/me/gift/***")]
    [InlineData("/api/me/gift/" + Code + "/activation", "/api/me/gift/***/activation")]
    [InlineData("/api/me/m/" + Code, "/api/me/m/***")]
    [InlineData("/api/me/m/" + Code + "/joining", "/api/me/m/***/joining")]
    [InlineData("/invite/" + Code + "/accept", "/invite/***/accept")]
    [InlineData("/api/me/invite/" + Code + "/acceptance", "/api/me/invite/***/acceptance")]
    [InlineData("/practitioner/students/invite", "/practitioner/students/invite")]
    [InlineData("/account/sign-in?returnUrl=%2Fgift%2F" + Code, "/account/sign-in?returnUrl=%2Fgift%2F***")]
    [InlineData("/error?from=%252fgift%252f" + Code + "&a=1", "/error?from=%252fgift%252f***&a=1")]
    [InlineData("/s/breath/buy/1?gift=1", "/s/breath/buy/1?gift=1")]
    [InlineData("/me/payments", "/me/payments")]
    public void OnlyTheCodeIsMasked(string address, string expected) => Assert.Equal(expected, SecretPathRedactionEnricher.Redact(address));

    [Fact]
    public void ARequestSpan_LeavesForTheExporterWithoutTheCode()
    {
        using var span = new Activity("GET /gift/{Code}");
        span.SetTag("url.path", $"/gift/{Code}").SetTag("url.query", "?a=1");

        new SecretPathActivityProcessor().OnEnd(span);

        Assert.Equal("/gift/***", span.GetTagItem("url.path"));
        Assert.Equal("?a=1", span.GetTagItem("url.query"));
    }

    [Fact]
    public void TheGiftPage_CarriesNoAnalytics() => Assert.Equal(AnalyticsRouteKind.None, AnalyticsRoutes.KindOf($"/gift/{Code}"));

    [Theory]
    [InlineData("/gift/" + Code, true)]
    [InlineData("/s/breath/buy/0f8fad5b-d9cb-469f-a165-70867728950e", true)]
    [InlineData("/s/breath/buy/0f8fad5b-d9cb-469f-a165-70867728950e?gift=1", true)]
    [InlineData("/me/feed", false)]
    [InlineData("/gift/short", false)]
    [InlineData("/gift/" + Code + "/more", false)]
    [InlineData("/gift/" + Code + "?next=//evil.example", false)]
    [InlineData("//evil.example/gift/" + Code, false)]
    [InlineData("/s/breath/buy/0f8fad5b-d9cb-469f-a165-70867728950e?purchase=1", false)]
    [InlineData("/s//buy/0f8fad5b-d9cb-469f-a165-70867728950e", false)]
    [InlineData("/s/a%2F..%2Fadmin/buy/0f8fad5b-d9cb-469f-a165-70867728950e", false)]
    [InlineData("/s/breath/%D1%88%D1%83%D0%BA%D0%B0%D1%8E?format=Group&days=2&parts=4&send=1", true)]
    [InlineData("/p/maria-bondar/%D1%88%D1%83%D0%BA%D0%B0%D1%8E?what=Yin%20Yoga&format=Online&days=10&parts=1&level=Experienced&send=1", true)]
    [InlineData("/s/breath/%D1%88%D1%83%D0%BA%D0%B0%D1%8E", true)]
    [InlineData("/s/breath/%D1%88%D1%83%D0%BA%D0%B0%D1%8E?next=/me&send=1", false)]
    [InlineData("/s/breath/%D1%88%D1%83%D0%BA%D0%B0%D1%8E?send=//evil.example", false)]
    [InlineData("/%D1%88%D1%83%D0%BA%D0%B0%D1%8E?city=kyiv&district=podil&send=1", true)]
    [InlineData("/s/breath/шукаю?send=1", false)]
    [InlineData("/x/breath/%D1%88%D1%83%D0%BA%D0%B0%D1%8E?send=1", false)]
    [InlineData("//s/breath/%D1%88%D1%83%D0%BA%D0%B0%D1%8E?send=1", false)]
    [InlineData("/s/a%2F..%2Fadmin/%D1%88%D1%83%D0%BA%D0%B0%D1%8E?send=1", false)]
    [InlineData("/p/maria-bondar?plan=vinyasa-basics&start=1", true)]
    [InlineData("/s/syntez?plan=vinyasa-basics&start=1", true)]
    [InlineData("/p/maria-bondar?plan=vinyasa-basics", false)]
    [InlineData("/p/maria-bondar?start=1&plan=vinyasa-basics", false)]
    [InlineData("/p/maria-bondar?plan=vinyasa-basics&start=1&x=1", false)]
    [InlineData("/p/maria-bondar?plan=a%2F..%2Fadmin&start=1", false)]
    [InlineData("/x/maria-bondar?plan=vinyasa-basics&start=1", false)]
    [InlineData("/p/maria-bondar/book?plan=vinyasa-basics&start=1", false)]
    [InlineData(null, false)]
    public void OnlyAGiftItsPurchaseStepASeekFormAndAPlanStart_AreKeptAcrossTheNameGate(string? returnUrl, bool kept)
        => Assert.Equal(kept, RegistrationReturnCookie.IsCarried(returnUrl));

    [Theory]
    [InlineData("Олена", "Олена")]
    [InlineData("  Olena Koval ", "Olena Koval")]
    [InlineData("+380501234567", null)]
    [InlineData("380 50 123-45-67", null)]
    [InlineData("+380 •• ••• 45 67", null)]
    [InlineData("тел. 050 123 45 67", null)]
    [InlineData("olena@example.com", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void OnlyAName_HeadsAGift(string? displayName, string? shown) => Assert.Equal(shown, GiftGiverName.Presentable(displayName));

    private sealed class CollectingSink(List<LogEvent> events) : Serilog.Core.ILogEventSink
    {
        public void Emit(LogEvent logEvent) => events.Add(logEvent);
    }
}
