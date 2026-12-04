// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using Bunit.TestDoubles;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Relationships;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12147 layer 3 — the public «Шукаю» form (boards SeekForm, SeekFormSent, DeskSeekForm; D52-X63). Dark behind Release.Relationships.Seek; the chips
// are the request; a signed-in student sends at once and lands on «Запит надіслано»; a guest is asked for the phone only at «Надіслати запит» (D19-R4),
// and a refused code comes back to the code step with every chip still in the form the door is posted to.
public sealed class SeekFormPageTests : FlowOSTestContext
{
    private static readonly PlatformActorId Viewer = new(Guid.NewGuid());
    private static readonly TenantId Space = new(Guid.NewGuid());

    private readonly FakeSeekClient _client = new();

    public SeekFormPageTests()
    {
        Services.AddSingleton<ISeekFormClient>(_client);
        Services.AddScoped(_ => new SendPhoneVerificationCodeHandler(Substitute.For<IPhoneVerificationCodeRepository>(), Substitute.For<ISmsSender>()));
        Services.AddSingleton(new PublicBookingPhoneStandingRateLimiter(new ConfigurationBuilder().Build()));
        Services.AddScoped(_ => new PublicBookingCircuitClientIp());
    }

    private void FlagOn() => Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeek));

    private void SignedIn() =>
        this.AddAuthorization().SetAuthorized("student@example.com").SetClaims(new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, Viewer.Value.ToString()));

    // The query parameters come from the address, as in the app: bUnit refuses them as parameters.
    private IRenderedComponent<SeekFormPage> RenderAt(string path)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        return Render<SeekFormPage>(p => p.Add(c => c.Slug, "dykhannia"));
    }

    private static IEnumerable<AngleSharp.Dom.IElement> Chips(IRenderedComponent<SeekFormPage> cut, string text) =>
        cut.FindAll(".skf-chip").Where(c => c.TextContent.Trim() == text);

    private static void Tap(IRenderedComponent<SeekFormPage> cut, string text) => Chips(cut, text).Single().Click();

    [Fact]
    public void FlagOff_TheAddressReadsAsUnknown_AndNothingIsLookedUp()
    {
        var cut = RenderAt("/s/dykhannia/шукаю");

        Assert.Empty(cut.FindAll(".skf-chip"));
        Assert.Equal("This page does not exist.", cut.Find(".skf-lede").TextContent);
        Assert.Equal(0, _client.Lookups);
    }

    [Fact]
    public void SpaceForm_DrawsTheSpacesDisciplines_AndSendWaitsForFormatDayAndPart()
    {
        FlagOn();
        var cut = RenderAt("/s/dykhannia/шукаю");

        Assert.Equal("Простір Дихання", cut.Find(".skf-who-name").TextContent);
        Assert.Single(Chips(cut, "Інь-йога"));
        Assert.True(cut.Find(".skf-key").HasAttribute("disabled"));

        Tap(cut, "Group");
        Tap(cut, "Tue");
        Assert.True(cut.Find(".skf-key").HasAttribute("disabled"));

        Tap(cut, "evening");
        Assert.False(cut.Find(".skf-key").HasAttribute("disabled"));
    }

    [Fact]
    public void SignedIn_Send_GoesThroughTheClientWithTheChips_AndLandsOnSent()
    {
        FlagOn();
        SignedIn();
        var cut = RenderAt("/s/dykhannia/шукаю");

        Assert.Empty(cut.FindAll("input[name='phone']"));
        Tap(cut, "Інь-йога");
        Tap(cut, "Group");
        Tap(cut, "Tue");
        Tap(cut, "Thu");
        Tap(cut, "evening");
        Tap(cut, "Beginner");
        cut.Find(".skf-key").Click();

        var (student, target, state) = Assert.Single(_client.Sent);
        Assert.Equal(Viewer, student);
        Assert.Equal(SeekTargetKind.Space, target.Kind);
        Assert.Equal(new SeekFormState("Yin Yoga", SessionFormat.Group, SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, SeekLevel.Beginner), state);
        Assert.EndsWith($"?sent={_client.NextId}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void SignedIn_ARefusalIsShown_AndTheFormStays()
    {
        FlagOn();
        SignedIn();
        _client.Refuse = "relationships.seek_request_limit";
        var cut = RenderAt("/s/dykhannia/шукаю?format=Group&days=2&parts=4");

        cut.Find(".skf-key").Click();

        Assert.NotEmpty(cut.Find("[role='alert']").TextContent);
        Assert.NotEmpty(cut.FindAll(".skf-chip"));
    }

    [Fact]
    public void Sent_StatesTheRequestBack_WithTheDayItLapses()
    {
        FlagOn();
        SignedIn();
        _client.SentView = new SeekFormSent(
            new SeekFormState("Yin Yoga", SessionFormat.Group, SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, SeekLevel.Beginner),
            new DateTimeOffset(2099, 1, 3, 12, 0, 0, TimeSpan.Zero));
        var id = Guid.NewGuid();
        var cut = RenderAt($"/s/dykhannia/шукаю?sent={id}");

        Assert.Equal("Request sent", cut.Find(".skf-title").TextContent);
        var facts = cut.FindAll(".skf-fact").Select(f => f.TextContent).ToList();
        Assert.Contains("WhatІнь-йога", facts);
        Assert.Contains("WhenTue, Thu · evening", facts);
        Assert.Contains("WhereПростір Дихання", facts);
        Assert.Equal(id, _client.SentAsked);
        Assert.Contains(cut.FindAll("a"), a => a.GetAttribute("href") == "/s/dykhannia/classes");
    }

    [Fact]
    public void Form_HandsOnToTheScheduleItWasOpenedBeside()
    {
        FlagOn();

        Assert.Contains(RenderAt("/s/dykhannia/шукаю").FindAll("a"), a => a.GetAttribute("href") == "/s/dykhannia/classes");
    }

    [Fact]
    public void Sent_ForAnotherPerson_ShowsTheForm()
    {
        FlagOn();
        SignedIn();
        var cut = RenderAt($"/s/dykhannia/шукаю?sent={Guid.NewGuid()}");

        Assert.Equal("Which classes would you like?", cut.Find(".skf-title").TextContent);
    }

    [Fact]
    public void Guest_AnInvalidNumber_IsRefusedBeforeAnyCode()
    {
        FlagOn();
        var cut = RenderAt("/s/dykhannia/шукаю?format=Group&days=2&parts=4");

        cut.Find("input[name='phone']").Change("12");
        cut.Find(".skf-key").Click();

        Assert.NotEmpty(cut.Find("[role='alert']").TextContent);
        Assert.Empty(cut.FindAll("form.skf-code"));
        Assert.Empty(_client.Sent);
    }

    [Fact]
    public void Guest_ARefusedCode_ComesBackToTheCodeStep_WithEveryChipInTheDoorsForm()
    {
        FlagOn();
        var cut = RenderAt(SeekFormState.AppendTo("/s/dykhannia/шукаю",
        [
            new("what", "Yin Yoga"), new("format", "Online"), new("days", "10"), new("parts", "1"), new("level", "Experienced"),
            new("guestPhone", "+380501112233"), new("guestName", "Олена Коваль"), new("guestError", PhoneCodeCopy.IncorrectKey), new("guestAttemptsLeft", "2"),
        ]));

        var form = cut.Find("form.skf-code");
        Assert.Equal(PublicSeekGuestRegisterEndpoints.Path, form.GetAttribute("action"));
        string Field(string name) => cut.Find($"form.skf-code input[name='{name}']").GetAttribute("value") ?? string.Empty;
        Assert.Equal("Space", Field("Kind"));
        Assert.Equal("dykhannia", Field("Slug"));
        Assert.Equal("Yin Yoga", Field("What"));
        Assert.Equal("Online", Field("Format"));
        Assert.Equal("10", Field("Days"));
        Assert.Equal("1", Field("Parts"));
        Assert.Equal("Experienced", Field("Level"));
        Assert.Equal("+380501112233", Field("PhoneNumber"));
        Assert.Equal("Олена Коваль", Field("FullName"));
        Assert.NotEmpty(cut.Find("[role='alert']").TextContent);
    }

    [Fact]
    public void TeacherLink_FollowsSeekFormTeacher_TheHeadSaysWhatTheyTeach_AndTheCopyNamesThem()
    {
        FlagOn();
        var cut = RenderAt("/p/maria/шукаю");

        Assert.Equal("Марія Бондар", cut.Find(".skf-who-name").TextContent);
        Assert.Equal("Instructor · інь-йога, хатха", cut.Find(".skf-who-area").TextContent);
        Assert.Equal("Teacher's profile ›", cut.Find(".skf-head-link").TextContent);
        Assert.Equal("/p/dykhannia", cut.Find(".skf-head-link").GetAttribute("href"));
        Assert.Equal("Which class would you like?", cut.Find(".skf-title").TextContent);
        Assert.StartsWith("Марія Бондар will see your request and decide", cut.Find(".skf-lede").TextContent);
        Assert.Contains("Марія Бондар will see your request and your name.", cut.Find(".skf-consent").TextContent);
        Assert.Equal("Teacher's schedule ›", cut.Find(".skf-link").TextContent);
        Assert.Equal(1, _client.TeacherLookups);
    }

    [Fact]
    public void SpaceLink_HasNoTeacherProfileLinkInTheHead()
    {
        FlagOn();

        Assert.Empty(RenderAt("/s/dykhannia/шукаю").FindAll(".skf-head-link"));
    }

    [Fact]
    public void TeacherSent_OnlineRequest_SaysToWhom_AndWhereIsOnline_WithOneKeyAndNoShare()
    {
        FlagOn();
        SignedIn();
        _client.SentView = new SeekFormSent(new SeekFormState("Yin Yoga", SessionFormat.Online, SeekDays.Saturday, PartsOfDay.Morning, null),
            new DateTimeOffset(2099, 1, 3, 12, 0, 0, TimeSpan.Zero));
        var cut = RenderAt($"/p/maria/шукаю?sent={Guid.NewGuid()}");

        var facts = cut.FindAll(".skf-fact").Select(f => f.TextContent).ToList();
        Assert.Equal("ToМарія Бондар", facts[0]);
        Assert.Contains("Whereonline", facts);
        Assert.StartsWith("Марія Бондар will see it.", cut.Find(".skf-lede").TextContent);
        var key = Assert.Single(cut.FindAll(".skf-key"));
        Assert.Equal("Teacher's schedule", key.TextContent);
        Assert.Equal("/p/dykhannia", key.GetAttribute("href"));
        Assert.Empty(cut.FindAll(".skf-note"));
        Assert.EndsWith("My requests", cut.Find(".skf-foot").TextContent);
    }

    [Fact]
    public void TeacherSent_InPerson_HasNoWhereRow_TheTeacherDecidesThePlace()
    {
        FlagOn();
        SignedIn();
        _client.SentView = new SeekFormSent(new SeekFormState(null, SessionFormat.Group, SeekDays.Monday, PartsOfDay.Evening, null),
            new DateTimeOffset(2099, 1, 3, 12, 0, 0, TimeSpan.Zero));
        var cut = RenderAt($"/p/maria/шукаю?sent={Guid.NewGuid()}");

        var facts = cut.FindAll(".skf-fact").Select(f => f.TextContent).ToList();
        Assert.Contains("ToМарія Бондар", facts);
        Assert.DoesNotContain(facts, f => f.StartsWith("Where", StringComparison.Ordinal));
    }

    [Fact]
    public void SpaceSent_OnlineRequest_SaysOnline_NotTheSpacesName()
    {
        FlagOn();
        SignedIn();
        _client.SentView = new SeekFormSent(new SeekFormState(null, SessionFormat.Online, SeekDays.Monday, PartsOfDay.Evening, null),
            new DateTimeOffset(2099, 1, 3, 12, 0, 0, TimeSpan.Zero));
        var cut = RenderAt($"/s/dykhannia/шукаю?sent={Guid.NewGuid()}");

        var facts = cut.FindAll(".skf-fact").Select(f => f.TextContent).ToList();
        Assert.Contains("Whereonline", facts);
        Assert.DoesNotContain("WhereПростір Дихання", facts);
        Assert.DoesNotContain(facts, f => f.StartsWith("To", StringComparison.Ordinal));
        Assert.NotEmpty(cut.FindAll(".skf-note"));
    }

    private sealed class FakeSeekClient : ISeekFormClient
    {
        public int Lookups { get; private set; }
        public int TeacherLookups { get; private set; }
        public List<(PlatformActorId Student, SeekFormTarget Target, SeekFormState State)> Sent { get; } = [];
        public Guid NextId { get; } = Guid.NewGuid();
        public string? Refuse { get; set; }
        public SeekFormSent? SentView { get; set; }
        public Guid? SentAsked { get; private set; }

        public Task<SeekFormTarget?> FindSpaceAsync(string slug, CancellationToken cancellationToken)
        {
            Lookups++;
            return Task.FromResult<SeekFormTarget?>(new SeekFormTarget(
                SeekTargetKind.Space, slug, "Простір Дихання", "Поділ, Київ", null, Space, null, new SeekPlace("kyiv", "podil"),
                [new SeekDisciplineChip("Yin Yoga", "Інь-йога"), new SeekDisciplineChip("Hatha", "Хатха")]));
        }

        public Task<SeekFormTarget?> FindTeacherAsync(string slug, CancellationToken cancellationToken)
        {
            Lookups++;
            TeacherLookups++;
            return Task.FromResult<SeekFormTarget?>(new SeekFormTarget(
                SeekTargetKind.Teacher, slug, "Марія Бондар", "Київ", null, null, new PlatformActorId(Guid.NewGuid()), null,
                [new SeekDisciplineChip("Yin Yoga", "Інь-йога"), new SeekDisciplineChip("Hatha", "Хатха")]));
        }

        public Task<Guid> SendAsync(PlatformActorId student, SeekFormTarget target, SeekFormState state, CancellationToken cancellationToken)
        {
            if (Refuse is { } code)
                throw new InvalidOperationException(code);
            Sent.Add((student, target, state));
            return Task.FromResult(NextId);
        }

        public Task<SeekFormSent?> GetSentAsync(PlatformActorId student, Guid requestId, SeekFormTarget target, CancellationToken cancellationToken)
        {
            SentAsked = requestId;
            return Task.FromResult(student == Viewer ? SentView : null);
        }
    }
}
