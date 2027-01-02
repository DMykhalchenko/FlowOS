// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// A request that cannot be read, or asks for what the API does not have, is refused and stores nothing.
[Trait("Category", "RequiresContainer")]
public sealed class FirstPartyApiInputTests : FirstPartyApiEndpointTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("{\"provider\":\"sms\",\"token\":\"t\"}")]
    [InlineData("{\"provider\":\"fcm\",\"token\":\"\"}")]
    [InlineData("{\"provider\":\"fcm\"}")]
    [InlineData("not json")]
    public async Task APushTokenRequestThatCannotBeRead_IsRefused_AndStoresNothing(string body)
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        var response = await PutJsonAsync(client, "/api/me/push-token", ann.Access, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await TokensAsync(factory));
    }

    // #13964 — the token of the app lives for weeks, so its API neither deletes the account nor hands over the person's data.
    [Theory]
    [InlineData("POST", "/api/me/privacy/deletion")]
    [InlineData("DELETE", "/api/me/privacy")]
    [InlineData("GET", "/api/me/privacy/copy")]
    public async Task ThePrivacy_HasNoRouteForTheDeletionOrTheFile(string method, string path)
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);

        Assert.Contains((await SendAsync(client, method, path, person.Access)).StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"kind":"Bug","message":"   "}""")]
    [InlineData("""{"message":"Words"}""")]
    [InlineData("""{"kind":"Duplicate","message":"Words"}""")]
    [InlineData("""{"kind":"Praise","message":"Words"}""")]
    [InlineData("""{"kind":"Bug","message":"Words","handOver":true}""")]
    [InlineData("""{"kind":"Bug","message":"Words","space":"00000000-0000-0000-0000-000000000000"}""")]
    public async Task AReportAboutFlowOS_ThatIsNotWhole_IsRefused(string body)
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var person = (await SignInAsync(factory, client)).Access;

        var refused = await PostJsonAsync(client, "/api/me/feedback", person, body);

        Assert.Equal((HttpStatusCode.BadRequest, "invalid_request"), (refused.StatusCode, (await Json(refused)).RootElement.GetProperty("error").GetString()));
    }

    [Theory]
    [InlineData("PUT", "name", "{}")]
    [InlineData("PUT", "city", "not json")]
    [InlineData("GET", "notices", "")]
    [InlineData("GET", "notices?zone=Nowhere/Land", "")]
    [InlineData("POST", "notices/link", "{\"channel\":\"Pigeon\"}")]
    [InlineData("PUT", "quiet-hours", "{\"isEnabled\":true,\"zone\":\"Europe/Kyiv\"}")]
    [InlineData("PUT", "quiet-hours/pass-through", "{\"kinds\":\"Message\",\"zone\":\"Nowhere/Land\"}")]
    public async Task ASettingThatCannotBeRead_IsRefused(string method, string path, string body)
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);
        var request = new HttpRequestMessage(new HttpMethod(method), "/api/me/settings/" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", person.Access);
        if (body.Length > 0)
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(request)).StatusCode);
    }

    [Theory]
    [InlineData("conversations/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/messages", "[]")]
    [InlineData("conversations/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/read", "{}")]
    [InlineData("conversations/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/read", "{\"upTo\":\"yesterday\"}")]
    [InlineData("team-chats/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/read", "{}")]
    [InlineData("support/messages", "not json")]
    [InlineData("message-templates", "null")]
    public async Task ABodyOfTheMessagesThatCannotBeRead_IsRefused(string path, string body)
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/api/me/" + path, person.Access, body)).StatusCode);
    }
}
