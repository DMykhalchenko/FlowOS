// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Web.Components;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12052 (D52-X58): a trust signal is private — the person it concerns sees the direction and the count, never who gave it, in the UI
// AND in the API. The route that read another person's ledger by their id (`/shared/{counterpart}`, #4383) is gone; these hold it gone:
// no trust route takes a person's id, and the own-entries answer carries no trace of the signaller.
public sealed class TrustLedgerEndpointsPrivacyTests
{
    private static readonly WeightConfigVersion Version = new("neutral-v1");

    [Fact]
    public async Task NoTrustRoute_TakesAnotherPersonsId()
    {
        await using var app = Build(Substitute.For<ITrustLedgerRepository>());

        var routes = TrustRoutes(app);

        Assert.NotEmpty(routes);
        Assert.All(routes, r => Assert.Empty(r.RoutePattern.Parameters));
        Assert.DoesNotContain(routes, r => r.RoutePattern.RawText!.Contains("shared", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheOwnEntries_CarryNoTraceOfWhoGaveTheSignal()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var ledger = TrustLedger.Open(teacher);
        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(1m), TrustMultiplier.Neutral(),
            TrustSubjectRef.From(teacher), [TrustSubjectRef.From(teacher), TrustSubjectRef.From(student)], Version);
        var repository = Substitute.For<ITrustLedgerRepository>();
        repository.FindByActorAsync(teacher, Arg.Any<CancellationToken>()).Returns(ledger);
        await using var app = Build(repository);

        var (status, body) = await CallAsync(app, "/api/practitioner/trust/entries", teacher);

        Assert.Equal(StatusCodes.Status200OK, status);
        using var json = JsonDocument.Parse(body);
        var entry = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal(["actType", "effectiveDelta", "id", "occurredAt"], entry.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(student.Value.ToString("D"), body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(student.Value.ToString("N"), body, StringComparison.OrdinalIgnoreCase);
    }

    private static WebApplication Build(ITrustLedgerRepository repository)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(repository);
        builder.Services.AddScoped<GetTrustLedgerEntriesHandler>();
        builder.Services.AddSingleton<ITrustLedgerClient, TrustLedgerClient>();
        var app = builder.Build();
        app.MapTrustLedgerEndpoints();
        return app;
    }

    private static List<RouteEndpoint> TrustRoutes(WebApplication app) =>
        [.. ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(d => d.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/api/practitioner/trust", StringComparison.Ordinal))];

    private static async Task<(int Status, string Body)> CallAsync(WebApplication app, string route, PlatformActorId caller)
    {
        var endpoint = TrustRoutes(app).Single(e => e.RoutePattern.RawText == route);
        await using var scope = app.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, caller.Value.ToString())], "test"));
        context.Response.Body = new MemoryStream();

        await endpoint.RequestDelegate!(context);

        context.Response.Body.Position = 0;
        return (context.Response.StatusCode, await new StreamReader(context.Response.Body).ReadToEndAsync());
    }
}
