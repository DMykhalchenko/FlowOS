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

// What the token's person reads of others: the catalogue, pages, schedules, the calendar, requests and plans.
[Trait("Category", "RequiresContainer")]
public sealed class FirstPartyApiCatalogueTests : FirstPartyApiEndpointTests
{
    // #13874 — a class a person books stands in their own calendar and in nobody else's; who leads and hosts classes is told apart from who only comes to them.
    // #13923 — what a person has with a teacher is read and changed by that person alone: for anybody else the teacher is not theirs, and nothing they send touches the first one's contact.
    [Fact]
    public async Task ATeacher_IsReadAndChangedByTheirOwnStudentOnly()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Relationships:TeachersPage", "true"));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var teacher = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var stranger = await SignInAsync(factory, client);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Relationships.Application.Commands.EstablishTeacherEdgeHandler>()
                .HandleAsync(new(new PlatformActorId(teacher.UserId), new PlatformActorId(student.UserId)), CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Relationships.Application.Commands.ProvisionStudentProfileHandler>()
                .HandleAsync(new(new PlatformActorId(student.UserId), "Учень"), CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Relationships.Application.Commands.SetStudentContactSharingHandler>()
                .HandleAsync(new(new PlatformActorId(student.UserId), FlowOS.Modules.Relationships.Domain.ValueObjects.TeacherContactDisclosureKind.Email, true), CancellationToken.None);
        }

        var path = $"/api/me/teachers/{teacher.UserId}";
        using var mine = await Json(await SendAsync(client, "GET", "/api/me/teachers", student.Access));
        Assert.False(mine.RootElement.GetProperty("settingsOnly").GetBoolean());
        Assert.True(Row(mine).GetProperty("emailVisible").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", path, student.Access)).StatusCode);

        // The stranger has nothing with the teacher, so there is nothing for them to change.
        using var theirs = await Json(await SendAsync(client, "GET", "/api/me/teachers", stranger.Access));
        Assert.Empty(theirs.RootElement.GetProperty("mine").GetProperty("teachers").EnumerateArray());
        await RefusedAsync(await PutJsonAsync(client, path + "/contacts/email", stranger.Access, "{\"show\":false}"), "relationships.edge_not_found");
        await RefusedAsync(await SendAsync(client, "DELETE", path, stranger.Access), "relationships.edge_not_found");

        Assert.Equal(HttpStatusCode.NotFound, (await PutJsonAsync(client, path + "/contacts/telegram", student.Access, "{\"show\":false}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path + "/contacts/email", student.Access, "no")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutJsonAsync(client, path + "/contacts/email", student.Access, "{\"show\":false}")).StatusCode);
        using (var hidden = await Json(await SendAsync(client, "GET", "/api/me/teachers", student.Access)))
            Assert.False(Row(hidden).GetProperty("emailVisible").GetBoolean());

        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path + "/favorite", student.Access, "{}")).StatusCode);
        using (var marked = await Json(await PutJsonAsync(client, path + "/favorite", student.Access, "{\"favorite\":true}")))
            Assert.Equal(teacher.UserId, Assert.Single(marked.RootElement.EnumerateArray()).GetProperty("actorId").GetProperty("value").GetGuid());
        using (var others = await Json(await SendAsync(client, "GET", "/api/me/teachers", stranger.Access)))
            Assert.Empty(others.RootElement.GetProperty("followed").EnumerateArray());

        // «Поруч» and the schedules are the public ones: the teacher finds everybody but themself.
        using (var nearby = await Json(await SendAsync(client, "GET", "/api/me/teachers/nearby?everywhere=true", teacher.Access)))
            Assert.DoesNotContain(nearby.RootElement.GetProperty("rows").EnumerateArray(), r => r.GetProperty("id").GetGuid() == teacher.UserId);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", path + "/schedule", stranger.Access)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", path, student.Access)).StatusCode);
        using var closed = await Json(await SendAsync(client, "GET", "/api/me/teachers", student.Access));
        Assert.DoesNotContain(closed.RootElement.GetProperty("mine").GetProperty("teachers").EnumerateArray(), Is);

        JsonElement Row(JsonDocument page) => page.RootElement.GetProperty("mine").GetProperty("teachers").EnumerateArray().Single(Is);
        bool Is(JsonElement row) => row.GetProperty("actorId").GetProperty("value").GetGuid() == teacher.UserId && row.GetProperty("viaSpace").ValueKind == JsonValueKind.Null;
        static async Task RefusedAsync(HttpResponseMessage response, string code) =>
            Assert.Equal((HttpStatusCode.Conflict, code), (response.StatusCode, (await Json(response)).RootElement.GetProperty("error").GetString()));
    }

    // #13973 — «Знайти» is the site's catalogue: the same teachers and spaces, read by the reader the public page uses, and only the order of the cities is the person's own.
    [Fact]
    public async Task TheCatalogue_IsThePublicOne_AndTheCityIsTheTokensPersonsOwn()
    {
        const string path = "/api/me/catalogue";
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var stranger = await SignInAsync(factory, client);
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Relationships.Application.Commands.ProvisionStudentProfileHandler>()
                .HandleAsync(new(new PlatformActorId(student.UserId), "Учень"), CancellationToken.None);

        using (var options = await Json(await SendAsync(client, "GET", path, student.Access)))
        {
            Assert.NotEmpty(options.RootElement.GetProperty("amenities").EnumerateArray());
            Assert.NotEmpty(options.RootElement.GetProperty("directions").EnumerateArray());
            Assert.False(options.RootElement.GetProperty("seekOn").GetBoolean());
        }

        const string everybody = "{\"disciplines\":[],\"take\":24}";
        const string everywhere = "{\"amenities\":[],\"disciplines\":[],\"take\":24}";
        using var teachers = await Json(await PostJsonAsync(client, path + "/teachers", student.Access, everybody));
        using var spaces = await Json(await PostJsonAsync(client, path + "/spaces", student.Access, everywhere));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var site = scope.ServiceProvider.GetRequiredService<FlowOS.Web.Public.IDirectoryReader>();
            Assert.Equal((await site.ReadTeachersAsync(new([], null, null, 24), CancellationToken.None)).Rows.Select(r => r.ProfileSlug), Slugs(teachers, "profileSlug"));
            Assert.Equal((await site.ReadSpacesAsync(new([], [], null, 24), CancellationToken.None)).Rows.Select(r => r.Slug), Slugs(spaces, "slug"));
        }

        Assert.NotEmpty(Slugs(spaces, "slug"));
        using (var others = await Json(await PostJsonAsync(client, path + "/spaces", stranger.Access, everywhere)))
            Assert.Equal(Slugs(spaces, "slug"), Slugs(others, "slug"));

        using (var totals = await Json(await SendAsync(client, "GET", path + "/totals", student.Access)))
            Assert.Equal(Slugs(spaces, "slug").Count, totals.RootElement.GetProperty("spaces").GetInt32());

        var space = spaces.RootElement.GetProperty("rows")[0].GetProperty("tenantId").GetGuid();
        var unlisted = Guid.NewGuid();
        using (var schedule = await Json(await PostJsonAsync(client, path + "/schedule", student.Access, $"{{\"teachers\":[],\"spaces\":[\"{space}\",\"{unlisted}\"]}}")))
        {
            Assert.True(schedule.RootElement.GetProperty("byTenant").TryGetProperty(space.ToString(), out _));
            Assert.False(schedule.RootElement.GetProperty("byTenant").TryGetProperty(unlisted.ToString(), out _));
        }

        // What is not a request is refused, and a window is never wider than the limit.
        foreach (var list in new[] { "/teachers", "/spaces", "/schedule" })
            Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, path + list, student.Access, "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, path + "/teachers", student.Access, "{\"disciplines\":[],\"take\":0}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, path + "/teachers", student.Access, "{\"disciplines\":[],\"take\":1000000}")).StatusCode);

        static List<string?> Slugs(JsonDocument page, string name) => [.. page.RootElement.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty(name).GetString())];
    }

    // #13999 — the page of a space is the public one: the same home the site draws, without the accounts behind the names, and the favourite is the caller's own.
    [Fact]
    public async Task ThePageOfASpace_IsThePublicOne_AndTheFavouriteIsTheCallersOwn()
    {
        const string path = "/api/me/catalogue/spaces/" + DemoBookableStandScenario.TenantSlug;
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var stranger = await SignInAsync(factory, client);
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);

        var renter = await SignInAsync(factory, client);
        await RentsAHallAsync(factory, renter.UserId, "Орендарка");

        await using var scope = factory.Services.CreateAsyncScope();
        var home = (await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Scheduling.IStudioPublicHomeClient>().GetAsync(DemoBookableStandScenario.TenantSlug, CancellationToken.None))!;
        Assert.Contains(home.Teachers, t => t.LinkedActorId is not null);
        Assert.Equal(renter.UserId, Assert.Single(home.RentingTeachersOrEmpty).LinkedActorId);

        using (var page = await Json(await SendAsync(client, "GET", path, student.Access)))
        {
            var shown = page.RootElement.GetProperty("home");
            Assert.Equal(home.Name, shown.GetProperty("name").GetString());
            Assert.Equal(home.UpcomingSlots.Select(s => s.Id), shown.GetProperty("upcomingSlots").EnumerateArray().Select(s => s.GetProperty("id").GetGuid()));
            Assert.Equal(home.Teachers.Select(t => t.DisplayName), shown.GetProperty("teachers").EnumerateArray().Select(t => t.GetProperty("displayName").GetString()));
            Assert.All(home.Teachers.Where(t => t.LinkedActorId is not null), t => Assert.DoesNotContain(t.LinkedActorId!.Value.ToString(), page.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase));
            Assert.Equal("Орендарка", Assert.Single(shown.GetProperty("rentingTeachers").EnumerateArray()).GetProperty("displayName").GetString());
            Assert.DoesNotContain(renter.UserId.ToString(), page.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Орендарка", page.RootElement.GetProperty("proposeTo").EnumerateArray().Select(t => t.GetProperty("name").GetString()));
        }

        Assert.Equal(JsonValueKind.False, await FavoriteAsync(student.Access));
        Assert.Equal(HttpStatusCode.NoContent, (await PutJsonAsync(client, path + "/favorite", student.Access, "{\"favorite\":true}")).StatusCode);
        Assert.Equal(JsonValueKind.True, await FavoriteAsync(student.Access));
        Assert.Equal(JsonValueKind.False, await FavoriteAsync(stranger.Access));
        Assert.Equal(JsonValueKind.Null, await FavoriteAsync(host.Access));
        Assert.Equal(HttpStatusCode.NoContent, (await PutJsonAsync(client, path + "/favorite", student.Access, "{\"favorite\":false}")).StatusCode);
        Assert.Equal(JsonValueKind.False, await FavoriteAsync(student.Access));

        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path + "/favorite", student.Access, "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/catalogue/spaces/no-such-space", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutJsonAsync(client, "/api/me/catalogue/spaces/no-such-space/favorite", student.Access, "{\"favorite\":true}")).StatusCode);

        async Task<JsonValueKind> FavoriteAsync(string access)
        {
            using var page = await Json(await SendAsync(client, "GET", path, access));
            return page.RootElement.GetProperty("favorite").ValueKind;
        }
    }

    // A switched-off space is told as its public page tells it, and has nothing to put among the favourites; a deactivated one is not there.
    [Fact]
    public async Task ASpaceThatIsNotPublic_ShowsNothingOfItsPage()
    {
        const string path = "/api/me/catalogue/spaces/" + DemoBookableStandScenario.TenantSlug;
        var at = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);

        await ChangeAsync(t => t.Suspend("test", "the space is paused for this test", at));
        using (var off = await Json(await SendAsync(client, "GET", path, student.Access)))
        {
            Assert.Equal(JsonValueKind.Null, off.RootElement.GetProperty("home").ValueKind);
            Assert.NotEmpty(off.RootElement.GetProperty("off").GetProperty("name").GetString()!);
            Assert.Equal(JsonValueKind.Null, off.RootElement.GetProperty("favorite").ValueKind);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await PutJsonAsync(client, path + "/favorite", student.Access, "{\"favorite\":true}")).StatusCode);

        await ChangeAsync(t => t.Deactivate("test", "the space is closed for this test", at));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, student.Access)).StatusCode);

        async Task ChangeAsync(Action<FlowOS.Modules.Platform.Domain.Tenants.Tenant> change)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var tenants = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();
            change((await tenants.FindBySlugAsync(DemoBookableStandScenario.TenantSlug, CancellationToken.None))!);
            await tenants.SaveChangesAsync(CancellationToken.None);
        }
    }

    // #14047 — the schedule of a space is the public one: the classes the site lists in the same window, and what the rows do not draw is not said.
    [Fact]
    public async Task TheScheduleOfASpace_IsThePublicOne_AndSaysWhatTheSpaceIsOnlyWhenAsked()
    {
        const string path = "/api/me/catalogue/spaces/" + DemoBookableStandScenario.TenantSlug + "/classes";
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);

        await using var scope = factory.Services.CreateAsyncScope();
        var from = TimeProvider.System.GetUtcNow().AddDays(-7);
        var to = from.AddDays(50);
        var site = (await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Scheduling.IPublicScheduleClient>().GetPublicCalendarAsync(DemoBookableStandScenario.TenantSlug, from, to, CancellationToken.None)).Slots;
        var ahead = site.Where(s => s.StartUtc > TimeProvider.System.GetUtcNow().AddMinutes(5)).Select(s => s.Id).ToHashSet();
        Assert.NotEmpty(ahead);

        using (var read = await Json(await SendAsync(client, "GET", path + Window(from, to) + "&head=true", student.Access)))
        {
            var slots = read.RootElement.GetProperty("slots").EnumerateArray().ToList();
            Assert.Subset(slots.Select(s => s.GetProperty("id").GetGuid()).ToHashSet(), ahead);
            Assert.Subset(site.Select(s => s.Id).ToHashSet(), slots.Select(s => s.GetProperty("id").GetGuid()).ToHashSet());
            Assert.All(slots, s =>
            {
                Assert.True(s.GetProperty("startUtc").GetDateTimeOffset() > TimeProvider.System.GetUtcNow().AddMinutes(-5));
                Assert.Equal(JsonValueKind.Null, s.GetProperty("description").ValueKind);
                Assert.Equal(JsonValueKind.Null, s.GetProperty("teacherAvatarRef").ValueKind);
                Assert.True(s.GetProperty("instructorNameableInMarkup").GetBoolean());
            });
            Assert.Equal(JsonValueKind.Object, read.RootElement.GetProperty("head").ValueKind);
            Assert.DoesNotContain("telephone", read.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        }

        using (var later = await Json(await SendAsync(client, "GET", path + Window(from, to), student.Access)))
            Assert.Equal(JsonValueKind.Null, later.RootElement.GetProperty("head").ValueKind);

        foreach (var wrong in new[] { "", Window(to, from), Window(from, from.AddDays(101)), "?from=soon&to=later" })
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "GET", path + wrong, student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/catalogue/spaces/no-such-space/classes" + Window(from, to), student.Access)).StatusCode);
    }

    // #14074 — a request from the page of a space goes to the teacher picked there and to nobody outside it, is the token's person's own, and joins the live one when sent again.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARequestForAClass_GoesToATeacherOfThatSpaceOnly_AsTheTokensPerson(bool seekOn)
    {
        const string path = "/api/me/catalogue/spaces/" + DemoBookableStandScenario.TenantSlug;
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Relationships:Seek", seekOn ? "true" : "false"));
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("uk");
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var stranger = await SignInAsync(factory, client);
        var renter = await SignInAsync(factory, client);
        await RentsAHallAsync(factory, renter.UserId, "Орендарка");

        Guid whom;
        using (var page = await Json(await SendAsync(client, "GET", path, student.Access)))
        {
            Assert.Equal(seekOn, page.RootElement.GetProperty("seekOn").GetBoolean());
            whom = page.RootElement.GetProperty("proposeTo").EnumerateArray().Single(t => t.GetProperty("name").GetString() == "Орендарка").GetProperty("key").GetGuid();
        }

        Assert.NotEqual(renter.UserId, whom);

        // Neither an account nor a key of nowhere reaches anybody; what is not a request is refused, and so is a space that is not there.
        foreach (var nobody in new[] { Guid.NewGuid(), stranger.UserId, renter.UserId })
            await RefusedAsync(path, Draft(nobody), HttpStatusCode.Conflict, "relationships.interest_request_unavailable");
        foreach (var wrong in new[] { "{}", "[]", Draft(whom).Replace("Hall", "Roof", StringComparison.Ordinal), Draft(whom).Replace("\"Hall\"", "99", StringComparison.Ordinal), Draft(whom).Replace("Yoga", " ", StringComparison.Ordinal) })
            await RefusedAsync(path, wrong, HttpStatusCode.BadRequest, "invalid_request");
        await RefusedAsync("/api/me/catalogue/spaces/no-such-space", Draft(whom), HttpStatusCode.NotFound, "not_found");
        Assert.Empty(await StoredAsync());

        for (var i = 0; i < 2; i++)
        {
            var sent = await PostJsonAsync(client, path + "/propose", student.Access, Draft(whom));
            if (i == 0 || seekOn)
                Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);
            else
                Assert.Equal(HttpStatusCode.Conflict, sent.StatusCode);
        }

        var stored = Assert.Single(await StoredAsync());
        Assert.Equal((student.UserId, renter.UserId), (stored.StudentId.Value, stored.PractitionerId!.Value.Value));
        Assert.Equal(seekOn ? "Yoga · У залі" : "Yoga · evenings · У залі", stored.Note);

        if (seekOn)
        {
            using var mine = await Json(await SendAsync(client, "GET", "/api/me/requests", student.Access));
            Assert.Equal(stored.Id.Value, Assert.Single(mine.RootElement.EnumerateArray()).GetProperty("id").GetGuid());
            using var others = await Json(await SendAsync(client, "GET", "/api/me/requests", stranger.Access));
            Assert.Empty(others.RootElement.EnumerateArray());
        }

        // The studio of a review account is there for nobody else (DEC-401).
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            (await db.Users.FindAsync(host.UserId))!.MarkAsReviewAccount(TimeProvider.System.GetUtcNow(), TimeProvider.System.GetUtcNow().AddDays(5));
            await db.SaveChangesAsync();
        }

        await RefusedAsync(path, Draft(whom), HttpStatusCode.NotFound, "not_found");

        static string Draft(Guid teacher) => $$"""{"whom":"{{teacher}}","what":"Yoga","format":"Hall","days":"Monday","parts":"Evening","when":"evenings"}""";

        async Task RefusedAsync(string space, string body, HttpStatusCode status, string code)
        {
            var answer = await PostJsonAsync(client, space + "/propose", student.Access, body);
            Assert.Equal((status, code), (answer.StatusCode, (await Json(answer)).RootElement.GetProperty("error").GetString()));
        }

        async Task<List<SessionInterestRequest>> StoredAsync()
        {
            await using var scope = factory.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Relationships.Infrastructure.Persistence.RelationshipsDbContext>()
                .Set<SessionInterestRequest>().AsNoTracking().ToListAsync();
        }
    }

    // A space that works for nobody, and the studio of a review account for everybody else (DEC-401), have no schedule.
    [Fact]
    public async Task ASpaceThatIsWithheldOrOff_HasNoSchedule()
    {
        const string slug = DemoBookableStandScenario.TenantSlug;
        var path = $"/api/me/catalogue/spaces/{slug}/classes" + Window(TimeProvider.System.GetUtcNow(), TimeProvider.System.GetUtcNow().AddDays(7));
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var stranger = await SignInAsync(factory, client);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", path, stranger.Access)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Infrastructure.Persistence.PlatformDbContext>();
            (await db.Users.FindAsync(host.UserId))!.MarkAsReviewAccount(TimeProvider.System.GetUtcNow(), TimeProvider.System.GetUtcNow().AddDays(5));
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, stranger.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", path, host.Access)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var tenants = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();
            (await tenants.FindBySlugAsync(slug, CancellationToken.None))!.Suspend("test", "the space is paused for this test", TimeProvider.System.GetUtcNow());
            await tenants.SaveChangesAsync(CancellationToken.None);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, host.Access)).StatusCode);
    }

    // #14059 — a page a teacher or a space wrote is the one anybody reads on the site: a draft, a taken-down page and a page of a switched-off space are not there.
    [Fact]
    public async Task AWrittenPage_IsThePublishedOne_AndADraftOrASwitchedOffSpaceHasNone()
    {
        var at = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var teacher = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var about = Slug.Create("about");
        var draft = Slug.Create("draft");
        ContentBlock[] blocks =
        [
            ContentBlock.CreateRichText(1, new RichTextPayload("## Що взяти")),
            ContentBlock.CreateCta(2, CtaPayload.AddressingFact("Розклад", TenantFact.ScheduleUrl)),
        ];
        string slug;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var actor = new PlatformActorId(teacher.UserId);
            var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Practitioner.Infrastructure.Persistence.PractitionerDbContext>();
            var profile = await db.Set<FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile>().SingleAsync(p => p.ActorId == actor);
            if (!profile.IsLinkable)
                profile.Activate();
            slug = profile.Slug.Value;
            await db.SaveChangesAsync();

            var space = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync(DemoBookableStandScenario.TenantSlug, CancellationToken.None))!.Id;
            var ofSpace = scope.ServiceProvider.GetRequiredService<IContentPageRepository>();
            var ofTeacher = scope.ServiceProvider.GetRequiredService<IPlatformContentPageRepository>();
            var published = ContentPage.Create(space, about, "Перше заняття", blocks, at);
            published.Publish(at);
            await ofSpace.AddAsync(published, CancellationToken.None);
            await ofSpace.AddAsync(ContentPage.Create(space, draft, "Чернетка", [ContentBlock.CreateRichText(1, new RichTextPayload("Ще ні"))], at), CancellationToken.None);
            await ofSpace.SaveChangesAsync(CancellationToken.None);

            var own = PlatformContentPage.Create(actor, about, "Про мене", at);
            own.UpdateContent("Про мене", [ContentBlock.CreateCta(1, CtaPayload.Literal("Мої заняття", $"/p/{slug}"))], null, at);
            own.Publish(at);
            await ofTeacher.AddAsync(own, CancellationToken.None);
            await ofTeacher.AddAsync(PlatformContentPage.Create(actor, draft, "Чернетка", at), CancellationToken.None);
            await ofTeacher.SaveChangesAsync(CancellationToken.None);
        }

        var spacePath = $"/api/me/catalogue/spaces/{DemoBookableStandScenario.TenantSlug}/pages";
        var teacherPath = $"/api/me/catalogue/teachers/{slug}/pages";
        using (var page = await Json(await SendAsync(client, "GET", spacePath + "/about", student.Access)))
        {
            var shown = page.RootElement.GetProperty("page");
            Assert.Equal("Перше заняття", shown.GetProperty("title").GetString());
            Assert.Equal(shown.GetProperty("tenantName").GetString(), page.RootElement.GetProperty("author").GetString());
            // The answer promises no order of its own: the view puts the blocks in theirs.
            var shownBlocks = shown.GetProperty("blocks").EnumerateArray().OrderBy(b => b.GetProperty("order").GetInt32()).ToArray();
            Assert.Equal(["RichText", "Cta"], shownBlocks.Select(b => b.GetProperty("blockType").GetString()));
            Assert.Equal($"/s/{DemoBookableStandScenario.TenantSlug}/classes", shownBlocks[1].GetProperty("ctaUrl").GetString());
        }

        using (var page = await Json(await SendAsync(client, "GET", teacherPath + "/about", student.Access)))
        {
            Assert.Equal("Про мене", page.RootElement.GetProperty("page").GetProperty("title").GetString());
            Assert.NotEmpty(page.RootElement.GetProperty("author").GetString()!);
            Assert.DoesNotContain(teacher.UserId.ToString(), page.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        }

        foreach (var absent in new[] { spacePath + "/draft", spacePath + "/no-such-page", teacherPath + "/draft", teacherPath + "/no-such-page", spacePath + "/Not_A-Slug", teacherPath + "/Not_A-Slug", "/api/me/catalogue/spaces/no-such-space/pages/about", "/api/me/catalogue/teachers/nobody-has-this/pages/about" })
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", absent, student.Access)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
            (await tenants.FindBySlugAsync(DemoBookableStandScenario.TenantSlug, CancellationToken.None))!.Suspend("test", "the space is paused for this test", at);
            await tenants.SaveChangesAsync(CancellationToken.None);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", spacePath + "/about", student.Access)).StatusCode);
    }

    // #13990 — «Заняття» is the site's catalogue: a page is what the public page is drawn from, and an address the site has no page at is a 404.
    [Fact]
    public async Task TheClasses_AreThePublicPages_AndAPageThatIsNotThere_IsNotFound()
    {
        const string path = "/api/me/classes";
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Classes:Catalogue", "true"));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);

        // The catalogue lists a space by the city of its address, which the stand has not, and shows nobody until it is known who is hidden (DEC-139), which a worker of the site finds out.
        await using var scope = factory.Services.CreateAsyncScope();
        await DemoPeople.EnsureStudioAddressAsync(scope.ServiceProvider, DemoBookableStandScenario.TenantSlug, DemoPeople.KyivPodil, CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Scheduling.Application.Hiding.IHiddenActorProjection>().MarkSeededAsync(CancellationToken.None);
        var site = scope.ServiceProvider.GetRequiredService<FlowOS.Web.ClassCatalogue.IClassCatalogueReader>();
        var root = await site.ReadPageAsync(new(null, null), CancellationToken.None);
        Assert.NotNull(root);
        var target = root.Pages.First(p => p.Target.City is not null && p.Classes > 0).Target;
        var asked = $"?city={target.City}" + (target.Group is null ? "" : $"&group={target.Group}") + (target.District is null ? "" : $"&district={target.District}");

        Assert.Equal(Shape(await site.ReadPageAsync(target, CancellationToken.None)), await BodyAsync(path + asked));
        Assert.Equal(Shape(root), await BodyAsync(path));
        Assert.Equal(Shape(await site.ReadCalendarAsync(target, CancellationToken.None)), await BodyAsync(path + "/calendar" + asked));

        var space = (await site.ReadPageAsync(target, CancellationToken.None))!.Content.Rows.First(r => r.SpaceSlug is not null).SpaceSlug;
        using (var peek = await Json(await SendAsync(client, "GET", $"{path}/peek?space={space}", student.Access)))
            Assert.NotEmpty(peek.RootElement.GetProperty("rows").EnumerateArray());

        foreach (var missing in new[] { "?city=atlantis", "?group=yoga", "/calendar?city=atlantis", "/peek?space=no-such-space", "/peek?teacher=no-such-teacher" })
            Assert.Equal((missing, HttpStatusCode.NotFound), (missing, (await SendAsync(client, "GET", path + missing, student.Access)).StatusCode));
        foreach (var unclear in new[] { "/peek", $"/peek?space={space}&teacher=olena" })
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "GET", path + unclear, student.Access)).StatusCode);

        async Task<string> BodyAsync(string address) => await (await SendAsync(client, "GET", address, student.Access)).Content.ReadAsStringAsync();
        static string Shape<T>(T value) => JsonSerializer.Serialize(value, FlowOS.Web.FirstParty.FirstPartyJson.Options);
    }

    // While the catalogue is not released the site has no page of it, and neither has the app.
    [Fact]
    public async Task TheClasses_AreNotThere_UntilTheyAreReleased()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);

        foreach (var path in new[] { "", "/calendar", "/peek?space=" + DemoBookableStandScenario.TenantSlug })
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/classes" + path, student.Access)).StatusCode);
    }

    // #13988 — the page of a teacher is the one anybody opens at /p/{slug}: a profile that is not public has none, not even for its owner, and only «В обраному» is the token person's own.
    [Fact]
    public async Task ThePageOfATeacher_IsThePublicOne_AndAProfileThatIsNotPublicHasNone()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var teacher = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var stranger = await SignInAsync(factory, client);
        string slug;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Practitioner.Infrastructure.Persistence.PractitionerDbContext>();
            var actor = new PlatformActorId(teacher.UserId);
            var profile = await db.Set<FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile>().SingleAsync(p => p.ActorId == actor);
            if (!profile.IsLinkable)
                profile.Activate();
            slug = profile.Slug.Value;
            var draft = FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile.Create(new PlatformActorId(stranger.UserId), "Чернетка");
            draft.SetSlug(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerSlug.From("not-public-yet"));
            db.Add(draft);
            await db.SaveChangesAsync();
        }

        var path = $"/api/me/catalogue/teachers/{slug}";
        using (var page = await Json(await SendAsync(client, "GET", path, student.Access)))
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var site = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Public.ITeacherPageReader>().ReadAsync(slug, null, CancellationToken.None);
            Assert.Equal(teacher.UserId, page.RootElement.GetProperty("profile").GetProperty("actorId").GetGuid());
            Assert.NotEmpty(site!.Sessions);
            Assert.Equal(site.Sessions.Select(s => s.SlotId), page.RootElement.GetProperty("sessions").EnumerateArray().Select(s => s.GetProperty("slotId").GetGuid()));
            Assert.Equal(["audiences", "avatarRef", "conducted", "favorite", "gifts", "hasGifts", "hasPlans", "instagram", "moreClasses", "pages", "peers", "profile", "seekOn", "sessions", "studios"],
                page.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.All(page.RootElement.GetProperty("studios").EnumerateArray(), s => Assert.Equal(["logoRef", "name", "slug"], s.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)));
            Assert.False(page.RootElement.GetProperty("favorite").GetBoolean());
        }

        Assert.Equal(HttpStatusCode.OK, (await PutJsonAsync(client, $"/api/me/teachers/{teacher.UserId}/favorite", student.Access, "{\"favorite\":true}")).StatusCode);
        Assert.Equal(JsonValueKind.True, await FavoriteAsync(student.Access));
        Assert.Equal(JsonValueKind.False, await FavoriteAsync(stranger.Access));
        Assert.Equal(JsonValueKind.Null, await FavoriteAsync(teacher.Access));

        foreach (var absent in new[] { "nobody-has-this", "not-public-yet" })
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", $"/api/me/catalogue/teachers/{absent}", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/catalogue/teachers/not-public-yet", stranger.Access)).StatusCode);

        async Task<JsonValueKind> FavoriteAsync(string access)
        {
            using var page = await Json(await SendAsync(client, "GET", path, access));
            return page.RootElement.GetProperty("favorite").ValueKind;
        }
    }

    // Until the page is released the app shows the older list, as the web does.
    [Fact]
    public async Task TheTeachersPage_SaysWhenItIsNotReleased()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        using var page = await Json(await SendAsync(client, "GET", "/api/me/teachers", ann.Access));

        Assert.True(page.RootElement.GetProperty("settingsOnly").GetBoolean());
    }

    // #13921 — a plan is its student's alone: for another person, its teacher included, it does not exist here.
    [Fact]
    public async Task APlan_IsReadAndChangedByItsStudent_AndByNobodyElse()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var teacher = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var (plan, path, first, last) = await EnrolIntoAPlanAsync(factory, teacher.UserId, student.UserId);
        var at = $"/api/me/plans/{plan}";

        foreach (var other in new[] { teacher.Access, (await SignInAsync(factory, client)).Access })
        {
            using var theirs = await Json(await SendAsync(client, "GET", "/api/me/plans", other));
            Assert.DoesNotContain(theirs.RootElement.EnumerateArray(), r => r.GetProperty("enrollmentId").GetGuid() == plan);
            foreach (var (method, address) in new[] { ("GET", at), ("GET", $"/api/me/plan-paths/{path}/steps"), ("POST", $"{at}/steps/{first}/complete"), ("POST", at + "/withdraw") })
                Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, method, address, other)).StatusCode);
        }

        using var own = await Json(await SendAsync(client, "GET", "/api/me/plans", student.Access));
        var row = own.RootElement.EnumerateArray().Single(r => r.GetProperty("enrollmentId").GetGuid() == plan);
        Assert.Equal((2, 0, "Active"), (row.GetProperty("requiredTotal").GetInt32(), row.GetProperty("requiredComplete").GetInt32(), row.GetProperty("status").GetString()));
        using var steps = await Json(await SendAsync(client, "GET", $"/api/me/plan-paths/{path}/steps", student.Access));
        Assert.Equal(["Стійка", "Удари"], steps.RootElement.EnumerateArray().Select(s => s.GetProperty("title").GetString()));

        using var marked = await Json(await SendAsync(client, "POST", $"{at}/steps/{first}/complete", student.Access));
        Assert.Equal("Active", marked.RootElement.GetProperty("status").GetString());
        using var read = await Json(await SendAsync(client, "GET", at, student.Access));
        Assert.Equal([first], read.RootElement.GetProperty("progress").EnumerateArray().Where(s => s.GetProperty("isComplete").GetBoolean()).Select(s => s.GetProperty("stepId").GetGuid()));

        var unknown = await SendAsync(client, "POST", $"{at}/steps/{Guid.NewGuid()}/complete", student.Access);
        Assert.Equal((HttpStatusCode.Conflict, "enrollment.step_not_in_path"), (unknown.StatusCode, (await Json(unknown)).RootElement.GetProperty("error").GetString()));

        using var finished = await Json(await SendAsync(client, "POST", $"{at}/steps/{last}/complete", student.Access));
        Assert.Equal("Completed", finished.RootElement.GetProperty("status").GetString());
        var late = await SendAsync(client, "POST", at + "/withdraw", student.Access);
        Assert.Equal((HttpStatusCode.Conflict, "enrollment.not_active"), (late.StatusCode, (await Json(late)).RootElement.GetProperty("error").GetString()));

        var (second, _, _, _) = await EnrolIntoAPlanAsync(factory, teacher.UserId, student.UserId);
        using var left = await Json(await SendAsync(client, "POST", $"/api/me/plans/{second}/withdraw", student.Access));
        Assert.Equal("Withdrawn", left.RootElement.GetProperty("status").GetString());
    }

    // #14065 — the learning plans of a page are the published ones anybody reads there. «Почати» is the token person's, once; a draft, a personal plan and one's own are refused.
    [Fact]
    public async Task TheLearningPlansOfAPage_AreThePublishedOnes_AndAreStartedByTheCaller_Once()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var teacher = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var stranger = await SignInAsync(factory, client);
        string slug;
        Guid space;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Practitioner.Infrastructure.Persistence.PractitionerDbContext>();
            var actor = new PlatformActorId(teacher.UserId);
            var profile = await db.Set<FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile>().SingleAsync(p => p.ActorId == actor);
            if (!profile.IsLinkable)
                profile.Activate();
            slug = profile.Slug.Value;
            await db.SaveChangesAsync();
            space = (await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>().FindBySlugAsync(DemoBookableStandScenario.TenantSlug, CancellationToken.None))!.Id.Value;
        }

        var (_, theirs, _, _) = await EnrolIntoAPlanAsync(factory, teacher.UserId, stranger.UserId);
        var owner = FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner.Studio(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(space));
        var ofSpace = await PublishAPlanAsync(factory, owner, published: true);
        var draft = await PublishAPlanAsync(factory, owner, published: false);
        var ofTeacher = $"/api/me/catalogue/teachers/{slug}/learning-plans";
        var ofTheSpace = $"/api/me/catalogue/spaces/{DemoBookableStandScenario.TenantSlug}/learning-plans";

        foreach (var (path, plan) in new[] { (ofTeacher, theirs), (ofTheSpace, ofSpace) })
        {
            using (var read = await Json(await SendAsync(client, "GET", path, student.Access)))
            {
                Assert.Contains(read.RootElement.EnumerateArray(), p => p.GetProperty("id").GetGuid() == plan);
                Assert.DoesNotContain(read.RootElement.EnumerateArray(), p => p.GetProperty("id").GetGuid() == draft);
                Assert.DoesNotContain(stranger.UserId.ToString(), read.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
            }

            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"{path}/{plan}/start", null)).StatusCode);

            var first = await StartedAsync(path, plan);
            Assert.Equal(first, await StartedAsync(path, plan));
            using var mine = await Json(await SendAsync(client, "GET", "/api/me/plans", student.Access));
            Assert.Single(mine.RootElement.EnumerateArray(), p => p.GetProperty("enrollmentId").GetGuid() == first);
        }

        // A plan is started on the page it stands on, and nobody starts their own.
        await RefusedAsync($"{ofTheSpace}/{draft}/start", student.Access, "enrollment.path_not_published");
        await RefusedAsync($"{ofTheSpace}/{theirs}/start", student.Access, "enrollment.path_not_published");
        await RefusedAsync($"{ofTeacher}/{theirs}/start", teacher.Access, "enrollment.cannot_enrol_in_own_plan");

        foreach (var absent in new[] { "/api/me/catalogue/teachers/nobody-has-this/learning-plans", "/api/me/catalogue/spaces/no-such-space/learning-plans" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", absent, student.Access)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", $"{absent}/{ofSpace}/start", student.Access)).StatusCode);
        }

        // The studio of a review account is there for that account alone (DEC-401).
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Infrastructure.Persistence.PlatformDbContext>();
            (await db.Users.FindAsync(teacher.UserId))!.MarkAsReviewAccount(TimeProvider.System.GetUtcNow(), TimeProvider.System.GetUtcNow().AddDays(5));
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", ofTheSpace, stranger.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", $"{ofTheSpace}/{ofSpace}/start", stranger.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", ofTheSpace, teacher.Access)).StatusCode);

        async Task<Guid> StartedAsync(string path, Guid plan)
        {
            using var started = await Json(await SendAsync(client, "POST", $"{path}/{plan}/start", student.Access));
            return started.RootElement.GetProperty("enrollmentId").GetGuid();
        }

        async Task RefusedAsync(string path, string access, string code)
        {
            var refused = await SendAsync(client, "POST", path, access);
            Assert.Equal((HttpStatusCode.Conflict, code), (refused.StatusCode, (await Json(refused)).RootElement.GetProperty("error").GetString()));
        }
    }

    // #13932 — a request for a class is its author's alone; the domain's refusals keep their codes.
    [Fact]
    public async Task ARequestForAClass_IsSentReadAndEndedByItsAuthor_AndByNobodyElse()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Relationships:Seek", "true"));
        var client = factory.CreateClient();
        var author = (await SignInAsync(factory, client)).Access;
        var other = (await SignInAsync(factory, client)).Access;
        const string Root = "/api/me/requests";
        const string Hatha = """{"discipline":"Hatha","format":"Group","days":"Tuesday, Thursday","parts":"Evening","level":"Beginner","city":"kyiv","district":"podil"}""";

        using var sent = await Json(await PostJsonAsync(client, Root, author, Hatha));
        var id = sent.RootElement.GetProperty("id").GetGuid();

        using var own = await Json(await SendAsync(client, "GET", Root, author));
        var row = own.RootElement.EnumerateArray().Single();
        Assert.Equal(id, row.GetProperty("id").GetGuid());
        Assert.Equal(("Group", "Tuesday, Thursday", "Evening", "Поділ", "Live"),
            (row.GetProperty("format").GetString(), row.GetProperty("days").GetString(), row.GetProperty("parts").GetString(), row.GetProperty("place").GetString(), row.GetProperty("state").GetString()));

        Assert.Equal(("Хатха", "Hatha"), (await DisciplineAsync("uk"), await DisciplineAsync("en")));
        async Task<string?> DisciplineAsync(string language)
        {
            using var list = await JsonInAsync(client, language, Root, author);
            return list.RootElement.EnumerateArray().Single().GetProperty("discipline").GetString();
        }

        using var theirs = await Json(await SendAsync(client, "GET", Root, other));
        Assert.Empty(theirs.RootElement.EnumerateArray());
        foreach (var act in new[] { "renew", "withdraw" })
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", $"{Root}/{id}/{act}", other)).StatusCode);

        foreach (var (body, status, error) in new[]
        {
            ("{}", HttpStatusCode.BadRequest, "invalid_request"),
            ("""{"format":99,"days":"Monday","parts":"Day","city":"kyiv"}""", HttpStatusCode.BadRequest, "invalid_request"),
            ("""{"format":"Group","days":"Monday","parts":"Day","city":"atlantis"}""", HttpStatusCode.Conflict, "relationships.seek_city_unknown"),
            ("""{"format":"Online","days":"Monday","parts":"Day","discipline":"no-such"}""", HttpStatusCode.Conflict, "relationships.interest_discipline_unknown"),
        })
        {
            var refused = await PostJsonAsync(client, Root, author, body);
            Assert.Equal((status, error), (refused.StatusCode, (await Json(refused)).RootElement.GetProperty("error").GetString()));
        }

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "POST", $"{Root}/{id}/renew", author)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "POST", $"{Root}/{id}/withdraw", author)).StatusCode);
        using var after = await Json(await SendAsync(client, "GET", Root, author));
        Assert.Empty(after.RootElement.EnumerateArray());
        var again = await SendAsync(client, "POST", $"{Root}/{id}/withdraw", author);
        Assert.Equal((HttpStatusCode.Conflict, "relationships.interest_request_not_open"), (again.StatusCode, (await Json(again)).RootElement.GetProperty("error").GetString()));
    }

    // #14038 — the form of a link: whose it is, one request through it however often it is sent, and what was sent for its author alone.
    [Fact]
    public async Task ARequestThroughALink_GoesToWhoseItIs_Once_AndIsReadBackByItsAuthorOnly()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Relationships:Seek", "true"));
        var client = factory.CreateClient();
        var author = (await SignInAsync(factory, client)).Access;
        var other = (await SignInAsync(factory, client)).Access;
        var space = $"/api/me/catalogue/spaces/{DemoBookableStandScenario.TenantSlug}/request";

        using var form = await Json(await SendAsync(client, "GET", space, author));
        Assert.Equal(("Space", DemoBookableStandScenario.TenantSlug), (form.RootElement.GetProperty("kind").GetString(), form.RootElement.GetProperty("slug").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(form.RootElement.GetProperty("name").GetString()));
        Assert.Equal(["areaLine", "disciplines", "kind", "logoRef", "name", "slug"], form.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));

        const string Choice = """{"format":"Group","days":"Tuesday, Thursday","parts":"Evening"}""";
        using var sent = await Json(await PostJsonAsync(client, space, author, Choice));
        using var repeated = await Json(await PostJsonAsync(client, space, author, Choice));
        var id = sent.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(id, repeated.RootElement.GetProperty("id").GetGuid());
        using var mine = await Json(await SendAsync(client, "GET", "/api/me/requests", author));
        Assert.Equal(id, mine.RootElement.EnumerateArray().Single().GetProperty("id").GetGuid());

        using var told = await Json(await SendAsync(client, "GET", $"{space}/{id}", author));
        var request = told.RootElement.GetProperty("request");
        Assert.Equal(("Group", "Tuesday, Thursday", "Evening"), (request.GetProperty("format").GetString(), request.GetProperty("days").GetString(), request.GetProperty("parts").GetString()));
        Assert.True(told.RootElement.GetProperty("expiresAtUtc").GetDateTimeOffset() > default(DateTimeOffset));

        foreach (var (path, person) in new[] { ($"{space}/{id}", other), ($"/api/me/requests/{id}", author), ($"{space}/{Guid.NewGuid()}", author) })
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, person)).StatusCode);

        foreach (var of in new[] { "spaces", "teachers" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", $"/api/me/catalogue/{of}/nobody-here/request", author)).StatusCode);
            var refused = await PostJsonAsync(client, $"/api/me/catalogue/{of}/nobody-here/request", author, Choice);
            Assert.Equal((HttpStatusCode.NotFound, "not_found"), (refused.StatusCode, (await Json(refused)).RootElement.GetProperty("error").GetString()));
        }

        var bad = await PostJsonAsync(client, space, author, """{"format":99,"days":"Monday","parts":"Day"}""");
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_request"), (bad.StatusCode, (await Json(bad)).RootElement.GetProperty("error").GetString()));
    }

    // #13932 — the release flag is the server's: while it is off the app is told so and leaves the page.
    [Fact]
    public async Task RequestsForAClass_WithTheFlagOff_AreNotServed()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var person = (await SignInAsync(factory, client)).Access;

        foreach (var (method, path) in new[] { ("GET", ""), ("POST", ""), ("POST", $"/{Guid.NewGuid()}/renew"), ("POST", $"/{Guid.NewGuid()}/withdraw"), ("GET", $"/{Guid.NewGuid()}") }
            .Select(r => (r.Item1, Path: "/api/me/requests" + r.Item2))
            .Concat(new[] { "spaces", "teachers" }.SelectMany(of => new[] { ("GET", $"/api/me/catalogue/{of}/any/request"), ("POST", $"/api/me/catalogue/{of}/any/request"), ("GET", $"/api/me/catalogue/{of}/any/request/{Guid.NewGuid()}") })))
        {
            var refused = await SendAsync(client, method, path, person);
            Assert.Equal((HttpStatusCode.NotFound, "seek_off"), (refused.StatusCode, (await Json(refused)).RootElement.GetProperty("error").GetString()));
        }
    }

    [Fact]
    public async Task TheCalendar_IsTheTokensOwn_AndSaysWhoCreates()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var other = await SignInAsync(factory, client);
        using var schedule = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slot = schedule.RootElement.GetProperty("slots").EnumerateArray().First();
        var slotId = slot.GetProperty("id").GetGuid();
        var start = slot.GetProperty("startUtc").GetDateTimeOffset();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slotId}\"}}")).StatusCode);
        var window = $"/api/me/calendar?from={At(start.AddDays(-1))}&to={At(start.AddDays(1))}";

        using var hers = await Json(await SendAsync(client, "GET", window, student.Access));
        using var hosts = await Json(await SendAsync(client, "GET", window, host.Access));
        using var theirs = await Json(await SendAsync(client, "GET", window, other.Access));

        var booked = Assert.Single(Classes(hers), c => c.GetProperty("id").GetGuid() == slotId);
        Assert.Equal("Attending", booked.GetProperty("calendarRole").GetString());
        Assert.Equal(JsonValueKind.String, booked.GetProperty("bookingId").ValueKind);
        Assert.False(hers.RootElement.GetProperty("creates").GetBoolean());
        Assert.True(hosts.RootElement.GetProperty("creates").GetBoolean());
        Assert.Contains(Classes(hosts), c => c.GetProperty("id").GetGuid() == slotId && c.GetProperty("calendarRole").GetString() is "Teaching" or "OwnSpace");
        Assert.Empty(Classes(theirs));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", window.Replace("/calendar?", "/calendar/followed?", StringComparison.Ordinal), student.Access)).StatusCode);

        static IEnumerable<JsonElement> Classes(JsonDocument answer) => answer.RootElement.GetProperty("classes").EnumerateArray();
    }

    [Theory]
    [InlineData("/api/me/calendar")]
    [InlineData("/api/me/calendar/followed")]
    public async Task ACalendarWithNoWindow_OrWithAYear_IsRefused(string path)
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);
        var from = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "GET", path, person.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "GET", $"{path}?from={At(from)}&to={At(from.AddYears(1))}", person.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "GET", $"{path}?from={At(from)}&to={At(from)}", person.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", $"{path}?from={At(from)}&to={At(from.AddDays(42))}", person.Access)).StatusCode);
    }

    [Fact]
    public async Task TheStudioSchedule_RefusesABadWindow_AndAnUnknownStudio()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await SendAsync(client, "GET", "/api/me/studios/some-studio/classes?from=2026-12-01T00:00:00Z&to=2027-03-01T00:00:00Z", ann.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/studios/no-such-studio/classes", ann.Access)).StatusCode);
    }
}
