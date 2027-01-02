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

// The account of the token's person: devices, settings, privacy, notices, conversations.
[Trait("Category", "RequiresContainer")]
public sealed class FirstPartyApiAccountTests : FirstPartyApiEndpointTests
{
    [Fact]
    public async Task Me_IsTheTokensPerson_AndTheListsOfTwoPeopleAreTheirOwn()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);

        using (var me = await Json(await SendAsync(client, "GET", "/api/me", ann.Access)))
        {
            Assert.Equal(ann.UserId, me.RootElement.GetProperty("actor_id").GetGuid());
            // The release flag of ADR-0031 is off unless a host turns it on (#14130).
            Assert.False(me.RootElement.GetProperty("saved_schedule").GetBoolean());
        }

        using var annDevices = await Json(await SendAsync(client, "GET", "/api/me/devices", ann.Access));
        var only = Assert.Single(annDevices.RootElement.EnumerateArray().ToList());
        Assert.True(only.GetProperty("this_device").GetBoolean());
        Assert.Equal("Pixel", only.GetProperty("label").GetString());

        using var bobBookings = await Json(await SendAsync(client, "GET", "/api/me/bookings", bob.Access));
        Assert.Equal(JsonValueKind.Array, bobBookings.RootElement.ValueKind);
        Assert.Empty(bobBookings.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task EndingADevice_IsForTheOwnerOnly_AndTheTokenStopsAtOnce()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);
        var annDevice = (await DeviceIdAsync(client, ann.Access));

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", "/api/me/devices/" + annDevice, bob.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", "/api/me", ann.Access)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", "/api/me/devices/" + annDevice, ann.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "GET", "/api/me", ann.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", "/api/me", bob.Access)).StatusCode);
    }

    [Fact]
    public async Task APushToken_IsStoredForTheCallersOwnSession_AndRotatedInPlace()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.NoContent, (await PutPushTokenAsync(client, ann.Access, "fcm", "token-1")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutPushTokenAsync(client, ann.Access, "apns", "token-2")).StatusCode);

        var rows = await TokensAsync(factory);
        var row = Assert.Single(rows);
        Assert.Equal(Guid.Parse(await DeviceIdAsync(client, ann.Access)), row.DeviceSessionId);
        Assert.Equal(ann.UserId, row.ActorId.Value);
        Assert.Equal(DevicePushTokenProvider.Apns, row.Provider);
        Assert.Equal("token-2", row.Token);
    }

    [Fact]
    public async Task AnOversizedPushToken_IsRefused_AndOneAtTheWidthIsKept()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.BadRequest, (await PutPushTokenAsync(client, ann.Access, "fcm", new string('a', 1025))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutPushTokenAsync(client, ann.Access, "fcm", new string('a', 1024))).StatusCode);
        Assert.Equal(1024, Assert.Single(await TokensAsync(factory)).Token.Length);
    }

    [Fact]
    public async Task RemovingAPushToken_IsTheCallersOwn_AndIdempotent()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);
        await PutPushTokenAsync(client, ann.Access, "fcm", "ann-token");
        await PutPushTokenAsync(client, bob.Access, "fcm", "bob-token");

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", "/api/me/push-token", ann.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", "/api/me/push-token", ann.Access)).StatusCode);

        var left = Assert.Single(await TokensAsync(factory));
        Assert.Equal("bob-token", left.Token);
    }

    [Fact]
    public async Task AChangedSecurityStamp_StopsTheNextRequest()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", "/api/me", ann.Access)).StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var user = await users.FindByIdAsync(ann.UserId.ToString());
            Assert.True((await users.UpdateSecurityStampAsync(user!)).Succeeded);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "GET", "/api/me", ann.Access)).StatusCode);
    }

    [Fact]
    public async Task SigningOutInTheShell_StopsTheAccessToken()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        await client.PostAsync("/connect/revoke", new FormUrlEncodedContent(new Dictionary<string, string> { ["client_id"] = Client, ["token"] = ann.Refresh }));

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "GET", "/api/me", ann.Access)).StatusCode);
    }

    [Fact]
    public async Task APerson_IsLimitedByTheirOwnBucket_NotByTheirNeighbours()
    {
        await using var factory = await FirstPartyHost.StartAsync(("FirstPartyAuth:RateLimit:Burst", "2"), ("FirstPartyAuth:RateLimit:RequestsPerMinute", "1"));
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", "/api/me", ann.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", "/api/me", ann.Access)).StatusCode);
        var limited = await SendAsync(client, "GET", "/api/me", ann.Access);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", "/api/me", bob.Access)).StatusCode);
    }

    // #13850 — «Події» are the token's own: what another person marks, hides or reads leaves them as they were. The booking's event is written by the host's own outbox worker, so the test waits for it.
    [Fact]
    public async Task TheEvents_AreReadMarkedAndHidden_ByTheirPersonOnly()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slotId = calendar.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slotId}\"}}")).StatusCode);

        for (var i = 0; i < 60 && await CountAsync(student.Access) == 0; i++)
            await Task.Delay(500);
        var before = await ListAsync(student.Access);
        var told = before.First(e => e.GetProperty("kind").GetString() == "Notification" && !e.GetProperty("isRead").GetBoolean());
        var id = told.GetProperty("id").GetGuid();
        Assert.Equal($"/me/event/{slotId}", told.GetProperty("detail").GetProperty("targetHref").GetString());

        Assert.DoesNotContain(await ListAsync(other.Access), e => e.GetProperty("id").GetGuid() == id);
        await TellAsync("POST", $"/api/me/events/{id}/read", other.Access);
        await TellAsync("POST", "/api/me/events/read", other.Access);
        await TellAsync("DELETE", $"/api/me/events/{id}", other.Access);
        Assert.Contains(await ListAsync(student.Access), e => e.GetProperty("id").GetGuid() == id && !e.GetProperty("isRead").GetBoolean());

        await TellAsync("POST", $"/api/me/events/{id}/read", student.Access);
        Assert.Contains(await ListAsync(student.Access), e => e.GetProperty("id").GetGuid() == id && e.GetProperty("isRead").GetBoolean());
        await TellAsync("DELETE", $"/api/me/events/{id}", student.Access);
        Assert.DoesNotContain(await ListAsync(student.Access), e => e.GetProperty("id").GetGuid() == id);

        async Task<int> CountAsync(string token)
        {
            using var count = await Json(await SendAsync(client, "GET", "/api/me/events/unread", token));
            return count.RootElement.GetProperty("count").GetInt32();
        }

        async Task<List<JsonElement>> ListAsync(string token)
        {
            using var list = await Json(await SendAsync(client, "GET", "/api/me/events", token));
            return [.. list.RootElement.EnumerateArray().Select(e => e.Clone())];
        }

        async Task TellAsync(string method, string path, string token) =>
            Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, method, path, token)).StatusCode);
    }

    // The words are the server's, so the caller says in which language.
    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public async Task TheEvents_AreInTheLanguageAskedFor(string language)
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slotId = calendar.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slotId}\"}}")).StatusCode);

        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
        JsonElement? detail = null;
        for (var i = 0; i < 60 && detail is null; i++)
        {
            using var list = await Json(await SendAsync(client, "GET", "/api/me/events", student.Access));
            detail = list.RootElement.EnumerateArray().Where(e => e.GetProperty("detail").ValueKind == JsonValueKind.Object).Select(e => (JsonElement?)e.GetProperty("detail").Clone()).FirstOrDefault();
            if (detail is null)
                await Task.Delay(500);
        }

        Assert.StartsWith(language == "uk" ? "Подія · " : "Event · ", detail!.Value.GetProperty("when").GetString(), StringComparison.Ordinal);
    }

    // #13856 — «Потребує дії» is the token's own, in the language asked for: a booking that owes money is a row for the person who made it and for nobody else.
    [Theory]
    [InlineData("uk", "Профіль")]
    [InlineData("en", "Profile")]
    public async Task TheActions_AreTheTokensOwn_InTheLanguageAskedFor(string language, string profile)
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        await TakeCardsAsync(factory);
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slotId = calendar.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slotId}\"}}")).StatusCode);
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);

        // The order of a new booking is opened a moment after it.
        var hers = await ActionsAsync(client, student.Access);
        for (var i = 0; i < 60 && !hers.Any(a => a.GetProperty("classId").ValueKind == JsonValueKind.String); i++)
        {
            await Task.Delay(500);
            hers = await ActionsAsync(client, student.Access);
        }

        using var theirs = await Json(await SendAsync(client, "GET", "/api/me/actions", other.Access));

        Assert.Contains(hers, a => a.GetProperty("classId").ValueKind == JsonValueKind.String && a.GetProperty("classId").GetGuid() == slotId);
        Assert.Contains(hers, a => a.GetProperty("kind").GetString() == "Profile" && a.GetProperty("name").GetString() == profile);
        Assert.DoesNotContain(theirs.RootElement.EnumerateArray(), a => a.GetProperty("classId").ValueKind == JsonValueKind.String);
    }

    // #13864 — the question about a finished class is asked of those who were there: another person neither reads it nor answers it, and their attempts leave the student's own question open.
    [Fact]
    public async Task HowItWent_IsAnsweredByTheOneWhoWasThere_AndByNobodyElse()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);
        var teacher = Guid.NewGuid();
        var question = "/api/me/reflections/" + await FinishAClassAsync(factory, student.UserId, teacher);
        var choice = $"{{\"subject\":\"{teacher}\",\"edgeKind\":\"Teacher\",\"sentiment\":\"Strengthened\"}}";

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", question, other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync(client, question + "/signals", other.Access, choice)).StatusCode);
        using (var presence = await Json(await SendAsync(client, "POST", question + "/presence", other.Access)))
            Assert.NotEqual("Confirmed", presence.RootElement.GetProperty("outcome").GetString());
        await SendAsync(client, "POST", question + "/finish", other.Access);

        using (var asked = await Json(await SendAsync(client, "GET", question, student.Access)))
        {
            Assert.Equal("Settled", asked.RootElement.GetProperty("presence").GetString());
            Assert.Contains(asked.RootElement.GetProperty("edges").EnumerateArray(), e => e.GetProperty("subject").GetGuid() == teacher && e.GetProperty("edgeKind").GetString() == "Teacher");
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, question + "/signals", student.Access, "{\"edgeKind\":\"Teacher\"}")).StatusCode);
        var self = $"{{\"subject\":\"{student.UserId}\",\"edgeKind\":\"Student\",\"sentiment\":\"Strengthened\"}}";
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync(client, question + "/signals", student.Access, self)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(client, question + "/signals", student.Access, choice)).StatusCode);
        var again = await PostJsonAsync(client, question + "/signals", student.Access, choice);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        using (var word = await Json(again))
            Assert.Equal("already_answered", word.RootElement.GetProperty("error").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "POST", question + "/finish", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "POST", question + "/finish", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", question, student.Access)).StatusCode);
        using var credit = await Json(await SendAsync(client, "GET", question + "/credit", student.Access));
        Assert.Equal(JsonValueKind.Array, credit.RootElement.GetProperty("badges").ValueKind);
    }

    // #13952 — «Безпека» is the token person's; the number comes masked, and who sees a contact is changed for them alone.
    [Fact]
    public async Task TheHelp_IsWhatTheSitePublishes_AndAnAnswerIsCountedForAKnownArticleOnly()
    {
        const string path = "/api/me/help";
        var counted = new List<(object? Article, object? Helpful)>();
        using var listener = new System.Diagnostics.Metrics.MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Name == "flowos_help_article_votes")
                l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            var named = tags.ToArray().ToDictionary(x => x.Key, x => x.Value);
            lock (counted)
                counted.Add((named["slug"], named["helpful"]));
        });
        listener.Start();
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        var published = factory.Services.GetRequiredService<FlowOS.Web.Help.IHelpCatalogue>();
        var files = new FlowOS.Web.Help.EmbeddedHelpCatalogue(typeof(Program).Assembly);
        var held = files.All.Where(a => published.Find(a.Slug) is null).Select(a => a.Slug).ToList();
        Assert.NotEmpty(held);
        using (var read = await Json(await SendAsync(client, "GET", path, ann.Access)))
            Assert.Equal(published.All.Select(a => a.Slug), read.RootElement.GetProperty("articles").EnumerateArray().Select(a => a.GetProperty("slug").GetString()));

        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(client, path + "/create-series/vote", ann.Access, """{"helpful":false}""")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, path + "/create-series/vote", ann.Access, "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path + "/no-such-article/vote", ann.Access, """{"helpful":true}""")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, $"{path}/{held[0]}/vote", ann.Access, """{"helpful":true}""")).StatusCode);
        Assert.Equal(("create-series", (object?)false), Assert.Single(counted));
    }

    [Fact]
    public async Task WhatIsNew_IsReadByTheTokensPerson_AndTheirVisitIsNobodyElses()
    {
        const string path = "/api/me/whats-new";
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);

        using (var fresh = await Json(await SendAsync(client, "GET", path, ann.Access)))
        {
            Assert.NotEmpty(fresh.RootElement.GetProperty("releases").EnumerateArray());
            Assert.Equal(["Client"], fresh.RootElement.GetProperty("audiences").EnumerateArray().Select(a => a.GetString()));
        }

        Assert.False(await VisitedAsync(ann), "reading must mark nothing");
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "POST", path + "/viewed", ann.Access)).StatusCode);
        Assert.True(await VisitedAsync(ann));
        Assert.False(await VisitedAsync(bob));

        async Task<bool> VisitedAsync(Shell person)
        {
            using var page = await Json(await SendAsync(client, "GET", path, person.Access));
            return page.RootElement.GetProperty("viewedOn").ValueKind != JsonValueKind.Null;
        }
    }

    [Fact]
    public async Task TheSecurity_IsReadAndSharedForTheTokensPersonOnly()
    {
        const string path = "/api/me/security";
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);

        using (var fresh = await Json(await SendAsync(client, "GET", path, ann.Access)))
        {
            Assert.Contains("•••", fresh.RootElement.GetProperty("phone").GetString());
            Assert.EndsWith("@flowos.local", fresh.RootElement.GetProperty("email").GetString());
            Assert.False(fresh.RootElement.GetProperty("sharing").GetProperty("hasProfile").GetBoolean());
        }

        // With no student profile there is nobody to show a contact to.
        Assert.Equal(HttpStatusCode.Conflict, (await ShareAsync(ann, "Phone", "false")).StatusCode);

        foreach (var person in new[] { ann, bob })
        {
            using var page = await Json(await SendAsync(client, "GET", "/api/me/disciplines", person.Access));
            var key = page.RootElement.GetProperty("disciplines")[0].GetProperty("key").GetString();
            Assert.Equal(HttpStatusCode.NoContent, (await PutJsonAsync(client, "/api/me/disciplines", person.Access, JsonSerializer.Serialize(new { chosen = new[] { key } }))).StatusCode);
        }

        var before = await PhoneSharedAsync(ann);
        Assert.Equal(before, await PhoneSharedAsync(bob));
        using (var answer = await Json(await ShareAsync(ann, "Phone", before ? "false" : "true")))
            Assert.Equal(!before, answer.RootElement.GetProperty("phone").GetBoolean());
        Assert.Equal(!before, await PhoneSharedAsync(ann));
        Assert.Equal(before, await PhoneSharedAsync(bob));

        Assert.Equal(HttpStatusCode.BadRequest, (await ShareAsync(ann, "Both", "true")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path + "/sharing", ann.Access, "{\"channel\":\"Phone\",\"audience\":\"Teachers\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path + "/sharing", ann.Access, "{\"channel\":\"Phone\",\"audience\":7,\"shared\":true}")).StatusCode);

        Task<HttpResponseMessage> ShareAsync(Shell person, string channel, string shared) =>
            PutJsonAsync(client, path + "/sharing", person.Access, $"{{\"channel\":\"{channel}\",\"audience\":\"Teachers\",\"shared\":{shared}}}");
        async Task<bool> PhoneSharedAsync(Shell person)
        {
            using var section = await Json(await SendAsync(client, "GET", path, person.Access));
            return section.RootElement.GetProperty("sharing").GetProperty("phone").GetBoolean();
        }
    }

    // #13964 — «Приватність»: each request is filed for the token's person alone, once while it is open; the correction opens their conversation with support.
    [Theory]
    [InlineData("uk", "Запит на виправлення даних · Мене записано відсутнім")]
    [InlineData("en", "Data correction request · Мене записано відсутнім")]
    public async Task ThePrivacy_IsReadAndAskedForTheTokensPersonOnly(string language, string firstMessage)
    {
        const string path = "/api/me/privacy";
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);

        using (var copied = await Json(await SendAsync(client, "POST", path + "/copy", ann.Access)))
            Assert.Equal("Open", copied.RootElement.GetProperty("copy").GetProperty("state").GetString());
        await RefusedAsync(await SendAsync(client, "POST", path + "/copy", ann.Access), HttpStatusCode.Conflict, "privacy.request_already_pending");

        foreach (var text in new[] { "   ", new string('a', 1001) })
            await RefusedAsync(await PostJsonAsync(client, path + "/correction", ann.Access, JsonSerializer.Serialize(new { text })), HttpStatusCode.BadRequest, "invalid_request");
        await RefusedAsync(await PostJsonAsync(client, path + "/correction", ann.Access, "{}"), HttpStatusCode.BadRequest, "invalid_request");

        using var sent = await Json(await CorrectAsync());
        var conversation = sent.RootElement.GetProperty("conversation").GetGuid();
        using (var thread = await Json(await SendAsync(client, "GET", $"/api/me/conversations/{conversation}", ann.Access)))
            Assert.Equal(firstMessage, thread.RootElement.GetProperty("messages").EnumerateArray().Single().GetProperty("text").GetString());
        await RefusedAsync(await CorrectAsync(), HttpStatusCode.Conflict, "privacy.request_already_pending");

        using (var mine = await Json(await SendAsync(client, "GET", path, ann.Access)))
        {
            Assert.Equal("Open", mine.RootElement.GetProperty("copy").GetProperty("state").GetString());
            Assert.True(mine.RootElement.GetProperty("correctionOpen").GetBoolean());
            Assert.Equal(JsonValueKind.Null, mine.RootElement.GetProperty("deletion").ValueKind);
        }

        using var theirs = await Json(await SendAsync(client, "GET", path, bob.Access));
        Assert.Equal(JsonValueKind.Null, theirs.RootElement.GetProperty("copy").ValueKind);
        Assert.False(theirs.RootElement.GetProperty("correctionOpen").GetBoolean());

        Task<HttpResponseMessage> CorrectAsync()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, path + "/correction") { Content = new StringContent("{\"text\":\" Мене записано відсутнім \"}", System.Text.Encoding.UTF8, "application/json") };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ann.Access);
            request.Headers.AcceptLanguage.ParseAdd(language);
            return client.SendAsync(request);
        }

        static async Task RefusedAsync(HttpResponseMessage answer, HttpStatusCode status, string error)
        {
            using var body = await Json(answer);
            Assert.Equal((status, error), (answer.StatusCode, body.RootElement.GetProperty("error").GetString()));
        }
    }

    // #13942 — a report from the app is the token's person's: their name and confirmed address come from the account, and its text opens their conversation with support in the language of the app.
    [Theory]
    [InlineData("uk", "Ідея · Додайте темну тему")]
    [InlineData("en", "Idea · Додайте темну тему")]
    public async Task AReportAboutFlowOS_IsStoredAsItsSenders_AndOpensTheirConversation(string language, string firstMessage)
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var sender = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var space = Guid.NewGuid();

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/me/feedback")
        {
            Content = new StringContent($$"""{"kind":"Idea","message":"  Додайте темну тему ","space":"{{space}}","handOver":true}""", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", sender.Access);
        request.Headers.AcceptLanguage.ParseAdd(language);
        using var receipt = await Json(await client.SendAsync(request));

        Guid? thread;
        using (var scope = factory.Services.CreateScope())
        {
            var stored = await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().FeedbackSubmissions.AsNoTracking().SingleAsync();
            Assert.Equal(receipt.RootElement.GetProperty("number").GetInt32(), stored.Number);
            Assert.Equal((FeedbackKind.Idea, "Додайте темну тему", FeedbackReplyChannel.Conversation, (Guid?)space, true),
                (stored.Kind, stored.Message, stored.ReplyChannel, stored.ContextSpaceId, stored.HandOverAllowed));
            Assert.Equal(DemoBookableStandScenario.HostEmail, stored.Email?.Value, ignoreCase: true);
            Assert.False(string.IsNullOrWhiteSpace(stored.Name));
            thread = stored.SupportThreadId;
        }

        using var conversation = await Json(await SendAsync(client, "GET", $"/api/me/conversations/{thread}", sender.Access));
        Assert.Equal(firstMessage, conversation.RootElement.GetProperty("messages").EnumerateArray().Single().GetProperty("text").GetString());
    }

    // The app's door has the throttle of the web's form (#4153), narrower than the limit of a person.
    [Fact]
    public async Task ReportsAboutFlowOS_OverTheLimitOfTheForm_AreRefused_AndNotStored()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var sender = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        const int PermitLimit = 5; // the default of the "feedback" policy

        for (var i = 0; i < PermitLimit; i++)
            Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, "/api/me/feedback", sender.Access, """{"kind":"Bug","message":"Words"}""")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await PostJsonAsync(client, "/api/me/feedback", sender.Access, """{"kind":"Bug","message":"Words"}""")).StatusCode);

        using var scope = factory.Services.CreateScope();
        Assert.Equal(PermitLimit, await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().FeedbackSubmissions.CountAsync());
    }

    // #13900 — the places are those of the token's person: a student has no space, and a stranger sees nothing of the studio's.
    [Fact]
    public async Task TheMenu_IsTheTokensOwn_InTheAskedLanguage()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);

        using var hers = await Json(await SendAsync(client, "GET", "/api/me/menu", student.Access));
        using var hosts = await Json(await SendAsync(client, "GET", "/api/me/menu", host.Access));

        Assert.Equal(JsonValueKind.Null, hers.RootElement.GetProperty("space").ValueKind);
        Assert.False(hers.RootElement.GetProperty("teaches").GetBoolean());
        Assert.Equal(DemoBookableStandScenario.StudentEmail, hers.RootElement.GetProperty("person").GetProperty("confirmedEmail").GetString());
        var space = hosts.RootElement.GetProperty("space");
        Assert.NotEmpty(space.GetProperty("name").GetString()!);
        Assert.Contains(space.GetProperty("all").GetProperty("tiles").EnumerateArray(), t => t.GetProperty("key").GetString() == "money");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me/menu")).StatusCode);

        Assert.NotEqual(await MoneyAsync("uk"), await MoneyAsync("en"));

        async Task<string?> MoneyAsync(string language)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/me/menu");
            request.Headers.Authorization = new("Bearer", host.Access);
            request.Headers.AcceptLanguage.ParseAdd(language);
            using var menu = await Json(await client.SendAsync(request));
            return menu.RootElement.GetProperty("space").GetProperty("all").GetProperty("tiles").EnumerateArray().Single(t => t.GetProperty("key").GetString() == "money").GetProperty("title").GetString();
        }
    }

    [Fact]
    public async Task TheMenusSearch_FindsThePersonsOwnRows()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        using var schedule = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slot = schedule.RootElement.GetProperty("slots").EnumerateArray().First();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slot.GetProperty("id").GetGuid()}\"}}")).StatusCode);
        var words = JsonSerializer.Serialize(new { query = slot.GetProperty("title").GetString() });

        using var cells = await Json(await SendAsync(client, "GET", "/api/me/menu/cells", student.Access));
        using var found = await Json(await PostJsonAsync(client, "/api/me/menu/search", student.Access, words));
        using var theirs = await Json(await PostJsonAsync(client, "/api/me/menu/search", other.Access, words));

        Assert.NotEmpty(cells.RootElement.EnumerateArray());
        Assert.Contains(found.RootElement.EnumerateArray(), h => h.GetProperty("count").GetInt32() > 0 && h.GetProperty("top").GetArrayLength() > 0);
        // #14125: the app opens a found class by itself.
        Assert.Contains(found.RootElement.EnumerateArray().Single(h => h.GetProperty("groupId").GetString() == "actual").GetProperty("top").EnumerateArray(),
            r => r.GetProperty("href").GetString() == $"/me/event/{slot.GetProperty("id").GetGuid()}");
        Assert.Empty(theirs.RootElement.EnumerateArray());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me/menu/cells")).StatusCode);
        foreach (var refused in new[] { "{}", "{\"query\":\" \"}", JsonSerializer.Serialize(new { query = new string('a', 101) }) })
            Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/api/me/menu/search", student.Access, refused)).StatusCode);
    }

    // #13892 — a conversation is its two sides' own. The student writes to the space and to «Підтримка FlowOS»; the host has the space's conversation in their list and can mark it, but it opens on the web; to anyone else it does not exist.
    [Fact]
    public async Task AConversation_IsItsSidesOnly_AndTheSpacesSideOpensOnTheWeb()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var other = await SignInAsync(factory, client);
        using var schedule = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slot = schedule.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slot}\"}}")).StatusCode);
        var id = await WriteAsTheSpaceAsync(factory, host.UserId, student.UserId, "Чекаємо на вас");
        var path = $"/api/me/conversations/{id}";

        var row = await RowAsync(student.Access, id);
        Assert.Equal(("Space", 1), (row.GetProperty("counterpartKind").GetString(), row.GetProperty("unreadCount").GetInt32()));
        Assert.Equal(1, await UnreadAsync(student.Access));

        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, path + "/messages", student.Access, "{\"text\":\"Дякую, буду\"}")).StatusCode);
        using (var thread = await Json(await SendAsync(client, "GET", path, student.Access)))
            Assert.Equal(["Чекаємо на вас", "Дякую, буду"], thread.RootElement.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("text").GetString()));
        using (var hits = await Json(await PostJsonAsync(client, path + "/search", student.Access, "{\"text\":\"чекаємо\"}")))
            Assert.Single(hits.RootElement.EnumerateArray());
        var now = At(TimeProvider.System.GetUtcNow());
        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(client, path + "/read", student.Access, $"{{\"upTo\":\"{Uri.UnescapeDataString(now)}\"}}")).StatusCode);
        Assert.Equal(0, await UnreadAsync(student.Access));

        // #14135 — a block: the host's message is refused as not delivered, the row says it is blocked and counts nothing, and a stranger blocks nothing.
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "PUT", path + "/block", other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "PUT", path + "/block", student.Access)).StatusCode);
        Assert.True((await RowAsync(student.Access, id)).GetProperty("isBlockedByMe").GetBoolean());
        Assert.False((await RowAsync(host.Access, id)).GetProperty("isBlockedByMe").GetBoolean());
        var space = (await RowAsync(host.Access, id)).GetProperty("actingForSpaceId").GetGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var undelivered = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Conversations.IConversationsClient>().SendAsync(host.UserId, space, id, "Ще раз", null, default);
            Assert.Equal((FlowOS.Web.Conversations.ConversationsResultKind.Refused, "conversations.not_delivered"), (undelivered.Kind, undelivered.Message));
        }

        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync(client, path + "/messages", student.Access, "{\"text\":\"А я пишу\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", path + "/block", student.Access)).StatusCode);
        Assert.False((await RowAsync(student.Access, id)).GetProperty("isBlockedByMe").GetBoolean());

        // #14135 — a complaint about the space's message goes to the person's conversation with support, in their words; a stranger's is «not found», one's own message is refused.
        Guid written, own;
        using (var thread = await Json(await SendAsync(client, "GET", path, student.Access)))
        {
            var messages = thread.RootElement.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("id").GetGuid()).ToList();
            (written, own) = (messages[0], messages[1]);
        }

        string Complaint(Guid message, string reason) => $"{{\"messageId\":\"{message}\",\"reason\":\"{reason}\",\"details\":\"Вже не вперше\"}}";
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path + "/reports", other.Access, Complaint(written, "Threat"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, path + "/reports", student.Access, Complaint(written, "Nonsense"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync(client, path + "/reports", student.Access, Complaint(own, "Threat"))).StatusCode);
        Guid support;
        using (var sent = await Json(await PostJsonAsync(client, path + "/reports", student.Access, Complaint(written, "Threat"))))
            support = sent.RootElement.GetProperty("id").GetGuid();
        using (var thread = await Json(await SendAsync(client, "GET", $"/api/me/conversations/{support}", student.Access)))
            Assert.EndsWith("\nВже не вперше", thread.RootElement.GetProperty("messages").EnumerateArray().Last().GetProperty("text").GetString(), StringComparison.Ordinal);
        using (var scope = factory.Services.CreateScope())
        {
            var complaint = (await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Platform.ISupportInboxAdminClient>().GetThreadAsync(support, default))!.Complaint!;
            Assert.Equal((space, "Чекаємо на вас"), (complaint.About.Id, complaint.Text));
        }

        // The host: the row is there with the space's name, the conversation itself is the web's.
        Assert.Equal(JsonValueKind.String, (await RowAsync(host.Access, id)).GetProperty("actingForSpaceId").ValueKind);
        Assert.Equal(1, await UnreadAsync(host.Access));
        var open = await SendAsync(client, "GET", path, host.Access);
        Assert.Equal(HttpStatusCode.Conflict, open.StatusCode);
        Assert.Contains("opens_on_web", await open.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path + "/messages", host.Access, "{\"text\":\"Від себе\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(client, path + "/read", host.Access, $"{{\"upTo\":\"{Uri.UnescapeDataString(now)}\"}}")).StatusCode);
        Assert.Equal(0, await UnreadAsync(host.Access));

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path + "/messages", other.Access, "{\"text\":\"Чужа\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path + "/search", other.Access, "{\"text\":\"чекаємо\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path + "/read", other.Access, $"{{\"upTo\":\"{Uri.UnescapeDataString(now)}\"}}")).StatusCode);

        async Task<JsonElement> RowAsync(string token, Guid conversation)
        {
            using var list = await Json(await SendAsync(client, "GET", "/api/me/conversations", token));
            return Assert.Single(list.RootElement.EnumerateArray(), r => r.GetProperty("conversationId").GetGuid() == conversation).Clone();
        }

        async Task<int> UnreadAsync(string token)
        {
            using var answer = await Json(await SendAsync(client, "GET", "/api/me/conversations/unread", token));
            return answer.RootElement.GetProperty("count").GetInt32();
        }
    }

    // The list has the conversations of every space the person runs, read from the account; the sign-in names one of them at most. The mark goes to the side the row is of.
    [Fact]
    public async Task TheConversationOfASpaceTheSignInDoesNotName_IsMarkedAsRead()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var second = await SignInAsync(factory, client);
        using var schedule = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slot = schedule.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slot}\"}}")).StatusCode);
        var id = await WriteAsTheSpaceAsync(factory, host.UserId, student.UserId, "Чекаємо на вас");
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, $"/api/me/conversations/{id}/messages", student.Access, "{\"text\":\"Дякую, буду\"}")).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var principals = scope.ServiceProvider.GetRequiredService<FlowOS.Web.Shell.IPersonPrincipalReader>();
            var space = Guid.Parse((await principals.ReadAsync(new(host.UserId)))!.FindFirst("tenant_id")!.Value);
            var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Infrastructure.Persistence.PlatformDbContext>();
            db.SpaceMembers.Add(FlowOS.Modules.Platform.Domain.Access.SpaceMember.CreateOwner(new(space), new(second.UserId), TimeProvider.System.GetUtcNow()));
            await db.SaveChangesAsync();
            Assert.Null((await principals.ReadAsync(new(second.UserId)))?.FindFirst("tenant_id"));
        }

        Assert.Equal(1, await UnreadAsync());
        var now = Uri.UnescapeDataString(At(TimeProvider.System.GetUtcNow()));
        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(client, $"/api/me/conversations/{id}/read", second.Access, $"{{\"upTo\":\"{now}\"}}")).StatusCode);
        Assert.Equal(0, await UnreadAsync());

        async Task<int> UnreadAsync()
        {
            using var list = await Json(await SendAsync(client, "GET", "/api/me/conversations", second.Access));
            return Assert.Single(list.RootElement.EnumerateArray(), r => r.GetProperty("conversationId").GetGuid() == id).GetProperty("unreadCount").GetInt32();
        }
    }

    // #13941 — «Написати»: the pair's one conversation, started by the token's person as themselves; whom they may not write to does not exist for them.
    [Fact]
    public async Task ANewConversation_IsStartedByThePersonAsThemselves_AndOnlyWithWhomTheyMayWriteTo()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var stranger = await SignInAsync(factory, client);
        using var schedule = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slot = schedule.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slot}\"}}")).StatusCode);
        Guid space;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var principal = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Shell.IPersonPrincipalReader>().ReadAsync(new PlatformActorId(host.UserId));
            space = Guid.Parse(principal!.FindFirst("tenant_id")!.Value);
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Relationships.Application.Commands.EstablishTeacherEdgeHandler>()
                .HandleAsync(new(new PlatformActorId(host.UserId), new PlatformActorId(student.UserId)), CancellationToken.None);
        }

        foreach (var (counterpart, kind) in new[] { ($"/api/me/people/{host.UserId}", "Person"), ($"/api/me/spaces/{space}", "Space") })
        {
            using (var empty = await Json(await SendAsync(client, "GET", counterpart + "/conversation", student.Access)))
            {
                Assert.Equal(JsonValueKind.Null, empty.RootElement.GetProperty("existingConversationId").ValueKind);
                Assert.False(string.IsNullOrWhiteSpace(empty.RootElement.GetProperty("counterpartName").GetString()));
            }

            var blank = await PostJsonAsync(client, counterpart + "/messages", student.Access, "{\"text\":\" \"}");
            Assert.Equal(HttpStatusCode.Conflict, blank.StatusCode);
            Assert.StartsWith("conversations.", (await Json(blank)).RootElement.GetProperty("error").GetString(), StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, counterpart + "/messages", student.Access, "[]")).StatusCode);

            using var first = await Json(await PostJsonAsync(client, counterpart + "/messages", student.Access, "{\"text\":\"Добрий день\"}"));
            var id = first.RootElement.GetProperty("id").GetGuid();
            using (var again = await Json(await PostJsonAsync(client, counterpart + "/messages", student.Access, "{\"text\":\"І ще одне\"}")))
                Assert.Equal(id, again.RootElement.GetProperty("id").GetGuid());
            using (var known = await Json(await SendAsync(client, "GET", counterpart + "/conversation", student.Access)))
                Assert.Equal(id, known.RootElement.GetProperty("existingConversationId").GetGuid());
            using var thread = await Json(await SendAsync(client, "GET", $"/api/me/conversations/{id}", student.Access));
            Assert.Equal(kind, thread.RootElement.GetProperty("header").GetProperty("counterpartKind").GetString());
            Assert.Equal(["Добрий день", "І ще одне"], thread.RootElement.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("text").GetString()));

            // For a stranger the same address answers as one nobody has.
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", counterpart + "/conversation", stranger.Access)).StatusCode);
            var nobody = counterpart[..counterpart.LastIndexOf('/')] + $"/{Guid.NewGuid()}/messages";
            var refused = await PostJsonAsync(client, counterpart + "/messages", stranger.Access, "{\"text\":\"Хто ви?\"}");
            var unknown = await PostJsonAsync(client, nobody, stranger.Access, "{\"text\":\"Хто ви?\"}");
            Assert.False(refused.IsSuccessStatusCode);
            Assert.Equal((unknown.StatusCode, await unknown.Content.ReadAsStringAsync()), (refused.StatusCode, await refused.Content.ReadAsStringAsync()));
        }

        // Not to oneself, and not to the space one leads.
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, $"/api/me/people/{host.UserId}/messages", host.Access, "{\"text\":\"Собі\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, $"/api/me/spaces/{space}/messages", host.Access, "{\"text\":\"Собі\"}")).StatusCode);
    }

    [Fact]
    public async Task TheFirstMessageToSupport_StartsTheCallersConversation_AndAnEmptyOneIsRefusedInTheDomainsWords()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);

        var empty = await PostJsonAsync(client, "/api/me/support/messages", person.Access, "{\"text\":\" \"}");
        Assert.Equal(HttpStatusCode.Conflict, empty.StatusCode);
        using (var refusal = await Json(empty))
            Assert.StartsWith("conversations.", refusal.RootElement.GetProperty("error").GetString(), StringComparison.Ordinal);

        Assert.Equal(JsonValueKind.Null, await ExistingAsync(person.Access));
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, "/api/me/support/messages", person.Access, "{\"text\":\"Не бачу запису\"}")).StatusCode);

        Assert.Equal(JsonValueKind.String, await ExistingAsync(person.Access));
        Assert.Equal(JsonValueKind.Null, await ExistingAsync(other.Access));

        async Task<JsonValueKind> ExistingAsync(string token)
        {
            using var answer = await Json(await SendAsync(client, "GET", "/api/me/support", token));
            return answer.RootElement.TryGetProperty("existingConversationId", out var id) ? id.ValueKind : JsonValueKind.Null;
        }
    }

    [Fact]
    public async Task TheNameAndTheCity_AreTheCallersOwn_AndARefusalIsWordsForThem()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);
        foreach (var user in new[] { person.UserId, other.UserId })
        {
            using var scope = factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Student.IStudentClient>().SetDisciplinePreferencesAsync(new PlatformActorId(user), "Олена", ["yoga"], CancellationToken.None);
        }

        Assert.Equal(("Олена Бондар", null), await SaveAsync(person.Access, "name", " Олена Бондар "));
        Assert.Equal(("Львів", null), await SaveAsync(person.Access, "city", "Львів"));
        var (kept, refusal) = await SaveAsync(person.Access, "name", " ");
        Assert.Equal("Олена Бондар", kept);
        Assert.Equal("Введіть ім’я.", refusal);

        Assert.Equal(("Олена Бондар", "Львів"), await ReadAsync(person.Access));
        Assert.Equal(("Олена", ""), await ReadAsync(other.Access));

        async Task<(string? Value, string? Refusal)> SaveAsync(string token, string field, string value)
        {
            var request = new HttpRequestMessage(HttpMethod.Put, "/api/me/settings/" + field) { Content = JsonContent.Create(new { value }) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.AcceptLanguage.ParseAdd("uk");
            using var answer = await Json(await client.SendAsync(request));
            return (answer.RootElement.GetProperty("value").GetString(), answer.RootElement.TryGetProperty("refusal", out var words) ? words.GetString() : null);
        }

        async Task<(string? Name, string? City)> ReadAsync(string token)
        {
            using var answer = await Json(await SendAsync(client, "GET", "/api/me/settings/profile", token));
            return (answer.RootElement.GetProperty("name").GetString(), answer.RootElement.GetProperty("city").GetString());
        }
    }

    // #14123 — the photo of the token's person: kept, refused in words with the old one left standing, and taken away.
    [Fact]
    public async Task ThePhoto_IsTheCallersOwn_AndWhatIsRefusedLeavesTheOldOne()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);
        byte[] face = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

        var (kept, none) = await ChangeAsync(person.Access, HttpMethod.Put, face, "image/jpeg");
        Assert.StartsWith("/media/", kept, StringComparison.Ordinal);
        Assert.Null(none);
        Assert.Equal(kept, await ReadPhotoAsync(person.Access));
        Assert.Null(await ReadPhotoAsync(other.Access));

        foreach (var (bytes, kind) in new[] { (face, "application/pdf"), (face, null), ([], "image/jpeg"), (new byte[(10 * 1024 * 1024) + 1], "image/jpeg") })
        {
            var (stands, refusal) = await ChangeAsync(person.Access, HttpMethod.Put, bytes, kind);
            Assert.Equal(kept, stands);
            Assert.False(string.IsNullOrWhiteSpace(refusal));
        }

        Assert.Equal((null, null), await ChangeAsync(person.Access, HttpMethod.Delete, null, null));
        Assert.Null(await ReadPhotoAsync(person.Access));

        async Task<(string? Photo, string? Refusal)> ChangeAsync(string token, HttpMethod method, byte[]? bytes, string? kind)
        {
            var request = new HttpRequestMessage(method, "/api/me/settings/photo") { Content = bytes is null ? null : new ByteArrayContent(bytes) };
            if (kind is not null)
                request.Content!.Headers.ContentType = new MediaTypeHeaderValue(kind);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.AcceptLanguage.ParseAdd("uk");
            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var answer = await Json(response);
            return (Text(answer, "photoSrc"), Text(answer, "refusal"));
        }

        async Task<string?> ReadPhotoAsync(string token)
        {
            using var answer = await Json(await SendAsync(client, "GET", "/api/me/settings/profile", token));
            return Text(answer, "photoSrc");
        }

        static string? Text(JsonDocument answer, string name) => answer.RootElement.TryGetProperty(name, out var value) ? value.GetString() : null;
    }

    [Fact]
    public async Task TheQuietHours_AreTheCallersOwn_AndComeBackByTheClockAskedFor()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.OK, (await PutJsonAsync(client, "/api/me/settings/quiet-hours", person.Access,
            "{\"isEnabled\":true,\"start\":\"23:00:00\",\"end\":\"08:00:00\",\"zone\":\"Asia/Tokyo\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutJsonAsync(client, "/api/me/settings/quiet-hours/pass-through", person.Access,
            "{\"kinds\":\"ClassChange, Message\",\"zone\":\"Asia/Tokyo\"}")).StatusCode);

        // Neither zone moves its clock in summer: Tokyo is one hour ahead of Singapore.
        Assert.Equal((true, "22:00:00", "07:00:00", "ClassChange, Message"), await ReadAsync(person.Access));
        Assert.False((await ReadAsync(other.Access)).On);

        async Task<(bool On, string? Start, string? End, string? Passes)> ReadAsync(string token)
        {
            using var answer = await Json(await SendAsync(client, "GET", "/api/me/settings/notices?zone=Asia/Singapore", token));
            var hours = answer.RootElement.GetProperty("quietHours");
            return (hours.GetProperty("isEnabled").GetBoolean(), hours.GetProperty("start").GetString(), hours.GetProperty("end").GetString(), hours.GetProperty("passThrough").GetString());
        }
    }

    [Fact]
    public async Task ATelegramLinkForASpaceTheCallerIsNoClientOf_IsNotMade()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);

        using var answer = await Json(await PostJsonAsync(client, "/api/me/settings/notices/link", person.Access, $"{{\"channel\":\"Telegram\",\"spaceId\":\"{Guid.NewGuid()}\"}}"));

        Assert.False(answer.RootElement.TryGetProperty("address", out var address) && address.ValueKind == JsonValueKind.String);
        Assert.Equal(JsonValueKind.String, answer.RootElement.GetProperty("refusal").ValueKind);
    }

    [Fact]
    public async Task ATemplate_IsItsPersonsOwn()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);
        const string body = "{\"title\":\"Вітання\",\"body\":\"Вітаю, {{name}}\"}";

        using var made = await Json(await PostJsonAsync(client, "/api/me/message-templates", person.Access, body));
        var path = "/api/me/message-templates/" + made.RootElement.GetProperty("id").GetGuid();

        Assert.Equal(1, await CountAsync(person.Access));
        Assert.Equal(0, await CountAsync(other.Access));
        Assert.Equal(HttpStatusCode.NotFound, (await PutJsonAsync(client, path, other.Access, body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", path, other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutJsonAsync(client, path, person.Access, body)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", path, person.Access)).StatusCode);
        Assert.Equal(0, await CountAsync(person.Access));

        async Task<int> CountAsync(string token)
        {
            using var list = await Json(await SendAsync(client, "GET", "/api/me/message-templates", token));
            return list.RootElement.GetArrayLength();
        }
    }

    // #13842 — the card says the person of the token and nobody else: the stand's student has given no name and does not teach, the stand's teacher has and does.
    // #13957 — a request is offered to the one who creates no classes, and only while the server takes requests.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ThePerson_IsTheTokensOwn_WithTheirOwnRoleWord(bool requests)
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Relationships:Seek", requests ? "true" : "false"));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var teacher = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);

        using var hers = await Json(await SendAsync(client, "GET", "/api/me/person", student.Access));
        Assert.Equal(string.Empty, hers.RootElement.GetProperty("name").GetString());
        Assert.Equal(DemoBookableStandScenario.StudentEmail, hers.RootElement.GetProperty("email").GetString());
        Assert.False(hers.RootElement.GetProperty("teaches").GetBoolean());
        Assert.Equal(JsonValueKind.Null, hers.RootElement.GetProperty("ownProfileHref").ValueKind);
        Assert.Equal((false, requests), (hers.RootElement.GetProperty("createsClasses").GetBoolean(), hers.RootElement.GetProperty("leavesRequests").GetBoolean()));

        using var theirs = await Json(await SendAsync(client, "GET", "/api/me/person", teacher.Access));
        Assert.NotEqual(string.Empty, theirs.RootElement.GetProperty("name").GetString());
        Assert.Equal(DemoBookableStandScenario.HostEmail, theirs.RootElement.GetProperty("email").GetString());
        Assert.True(theirs.RootElement.GetProperty("teaches").GetBoolean());
        Assert.Equal((true, false), (theirs.RootElement.GetProperty("createsClasses").GetBoolean(), theirs.RootElement.GetProperty("leavesRequests").GetBoolean()));
    }
}
