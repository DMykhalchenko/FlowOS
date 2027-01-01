// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using Bunit.TestDoubles;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Relationships;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #12147 layer 3 — the public «Шукаю» form (boards SeekForm, SeekFormSent, DeskSeekForm; D52-X63). Dark behind Release.Relationships.Seek; the chips
// are the request; a signed-in student sends at once and lands on «Запит надіслано»; a guest gives no name and no phone (D52-X63g, board
// SeekFormGuestSheet): «Надіслати запит» opens the sheet of ways to sign in, and the request is sent on the way back, only after a tap.
public sealed class SeekFormPageTests : FlowOSTestContext
{
    private static readonly PlatformActorId Viewer = new(Guid.NewGuid());
    private static readonly TenantId Space = new(Guid.NewGuid());

    private readonly FakeSeekClient _client = new();

    public SeekFormPageTests()
    {
        Services.AddSingleton<ISeekFormClient>(_client);
        Services.AddSingleton<Microsoft.AspNetCore.Authentication.IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.AddSingleton(FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCityReference.FromJson(
            """{ "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] } ] }""") as FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference);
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
        Assert.Contains("Простір Дихання will see your request and your name.", cut.Find(".skf-consent").TextContent);
        Assert.Single(Chips(cut, "Інь-йога"));
        Assert.False(cut.Find(".skf-key").HasAttribute("disabled"));
        Assert.Empty(cut.FindAll(".ffe"));

        cut.Find(".skf-key").Click();
        Assert.Empty(_client.Sent);
        Assert.Single(cut.FindAll("#skf-format-err"));
        Assert.Single(cut.FindAll("#skf-when-err"));
        Assert.Single(cut.FindAll("[data-testid=form-summary]"));

        Tap(cut, "Group");
        Tap(cut, "Tue");
        Assert.Empty(cut.FindAll("#skf-format-err"));
        Assert.Single(cut.FindAll("#skf-when-err"));

        Tap(cut, "evening");
        Assert.Empty(cut.FindAll(".ffe"));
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
        _client.SentView = new SeekRequestSent(
            new SeekRequestDraft("Yin Yoga", SessionFormat.Group, SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, SeekLevel.Beginner, null, null),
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

    // #13407: the door's answer stays in the address; a sheet the guest closed starts again at the list of ways, not at the old step and its error.
    [Fact]
    public void ASheetClosedOnADoorError_OpensAgainAtTheWays_WithNoError()
    {
        FlagOn();
        JSInterop.SetupModule($"./js/seek-intent.js?v={FlowOS.Web.AssetVersion.Current}").SetupVoid("mark", _ => true).SetVoidResult();
        var cut = RenderAt("/s/dykhannia/шукаю?format=Group&days=2&parts=4&phone=phone&phoneError=display_name_required");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=ws-phone-error]")));

        cut.Find(".fsh-scrim").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fsh-sheet")));
        cut.Find(".skf-key").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=ws-phone-row]")));
        Assert.Empty(cut.FindAll("[data-testid=ws-phone-error]"));
    }

    // #13407: the code step posts the form's address, so an attempt whose cookie has expired can still answer back here.
    [Fact]
    public void TheCodeStep_PostsTheFormsAddress_WithTheCodeAndTheResend()
    {
        FlagOn();
        var cut = RenderAt("/s/dykhannia/шукаю?format=Group&days=2&parts=4&phone=code");

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fsh-sheet form input[name=ReturnUrl]").Count));
        Assert.All(cut.FindAll(".fsh-sheet form input[name=ReturnUrl]"), input => Assert.StartsWith("/s/dykhannia/", input.GetAttribute("value")));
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

    // The sign of the tap (seek-intent.js): «Надіслати запит» leaves a short-lived mark for this form, the return reads it once.
    // `taken` is what the page finds when it looks — true only for a browser where THIS visitor pressed the key.
    private BunitJSModuleInterop SetupIntent(bool taken)
    {
        var module = JSInterop.SetupModule($"./js/seek-intent.js?v={FlowOS.Web.AssetVersion.Current}");
        module.SetupVoid("mark", _ => true).SetVoidResult();
        module.Setup<bool>("take", _ => true).SetResult(taken);
        return module;
    }

    private void SignInWays(params string[] schemes)
    {
        Services.AddSingleton<Microsoft.AspNetCore.Authentication.IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider(schemes));
        Services.AddSingleton<Microsoft.Extensions.Options.IOptions<FlowOS.Modules.Telegram.Application.PlatformTelegramBotOptions>>(
            Microsoft.Extensions.Options.Options.Create(new FlowOS.Modules.Telegram.Application.PlatformTelegramBotOptions()));
    }

    // D52-X63g (board SeekFormGuestSheet) — the form asks a guest for no name and no phone; «Надіслати запит» marks the tap and opens the
    // sheet of ways, and every way comes back to the form with its chips and `send=1`. Nothing is sent and nothing of the sheet is drawn before.
    [Fact]
    public void Guest_HasNoNameOrPhone_AndSendOpensTheWaysSheet_ThatReturnsWithTheChips()
    {
        FlagOn();
        SignInWays("Google", "Facebook");
        var intent = SetupIntent(taken: false);
        var cut = RenderAt("/s/dykhannia/шукаю?format=Group&days=2&parts=4");

        Assert.Empty(cut.FindAll("input[name='phone']"));
        Assert.Empty(cut.FindAll("input[name='name']"));
        Assert.Empty(cut.FindAll(".ws-rows"));

        cut.Find(".skf-key").Click();

        Assert.Equal("/s/dykhannia/%D1%88%D1%83%D0%BA%D0%B0%D1%8E", Assert.Single(intent.Invocations["mark"]).Arguments[0]);
        Assert.Equal("Where should we write when a class appears?", cut.Find(".ws-title").TextContent);
        var rows = cut.FindAll(".ws-row-name").Select(r => r.TextContent.Trim()).ToList();
        Assert.Equal(["Google", "Phone", "Other ways"], rows);
        Assert.Equal("Facebook, passkey", cut.FindAll("button.ws-row").Single(b => b.TextContent.Contains("Other ways", StringComparison.Ordinal)).QuerySelector(".ws-row-hint")!.TextContent.Trim());
        // D52-X95 (#12891): «Phone» is a step of this sheet, not a link to the sign-in page; the door's answer comes back here with the chips and `send=1`.
        Assert.DoesNotContain(cut.FindAll("a.ws-row"), a => a.TextContent.Contains("Phone", StringComparison.Ordinal));
        cut.Find("[data-testid=ws-phone-row]").Click();
        var back = cut.Find("form[action='/account/sign-in/phone'] input[name=ReturnUrl]").GetAttribute("value");
        Assert.Equal("/s/dykhannia/%D1%88%D1%83%D0%BA%D0%B0%D1%8E?format=Group&days=2&parts=4&send=1", back);
        Assert.Empty(_client.Sent);
    }

    // «Інші способи» opens Facebook and the passkey in place, and no e-mail row (D52-X63i: e-mail with a password only signs in
    // to an existing account); the passkey returns to the same address.
    [Fact]
    public void Guest_OtherWays_UnfoldFacebookAndThePasskey_AndNoEmail()
    {
        FlagOn();
        SignInWays("Google", "Facebook");
        SetupIntent(taken: false);
        var cut = RenderAt("/s/dykhannia/шукаю?format=Group&days=2&parts=4");
        cut.Find(".skf-key").Click();

        cut.FindAll("button.ws-row").Single(b => b.TextContent.Contains("Other ways", StringComparison.Ordinal)).Click();

        var rows = cut.FindAll(".ws-row-name").Select(r => r.TextContent.Trim()).ToList();
        Assert.Equal(["Google", "Phone", "Facebook", "Passkey"], rows);
        Assert.Empty(cut.FindAll("a.ws-row[href^='/account/sign-in?method=email']"));
        Assert.EndsWith("&send=1", cut.Find(".ws-row[data-passkey=sign-in]").GetAttribute("data-return-url"));
    }

    // The return: signed in now, `send=1` and the browser still holding the mark of the tap — the request goes with the chips it carried.
    [Fact]
    public void ReturningSignedIn_WithTheMarkOfTheTap_SendsTheRequest()
    {
        FlagOn();
        SignedIn();
        SetupIntent(taken: true);
        var cut = RenderAt("/s/dykhannia/шукаю?format=Group&days=2&parts=4&send=1");

        cut.WaitForAssertion(() => Assert.Single(_client.Sent));
        var (student, _, state) = _client.Sent[0];
        Assert.Equal(Viewer, student);
        Assert.Equal(new SeekFormState(null, SessionFormat.Group, SeekDays.Tuesday, PartsOfDay.Evening, null), state);
        Assert.EndsWith($"?sent={_client.NextId}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // A link alone never sends: `send=1` without the mark (an address passed on in a chat) leaves the form as it was and drops the marker.
    [Fact]
    public void ReturningSignedIn_WithoutTheMark_SendsNothing_AndDropsTheMarker()
    {
        FlagOn();
        SignedIn();
        var intent = SetupIntent(taken: false);
        var cut = RenderAt("/s/dykhannia/шукаю?format=Group&days=2&parts=4&send=1");

        cut.WaitForAssertion(() => Assert.Single(intent.Invocations["take"]));
        Assert.Empty(_client.Sent);
        var uri = Services.GetRequiredService<NavigationManager>().Uri;
        Assert.DoesNotContain("send=1", uri);
        Assert.Contains("format=Group", uri);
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
        _client.SentView = new SeekRequestSent(
            new SeekRequestDraft("Yin Yoga", SessionFormat.Online, SeekDays.Saturday, PartsOfDay.Morning, null, null, null),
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
        _client.SentView = new SeekRequestSent(
            new SeekRequestDraft(null, SessionFormat.Group, SeekDays.Monday, PartsOfDay.Evening, null, null, null),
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
        _client.SentView = new SeekRequestSent(
            new SeekRequestDraft(null, SessionFormat.Online, SeekDays.Monday, PartsOfDay.Evening, null, null, null),
            new DateTimeOffset(2099, 1, 3, 12, 0, 0, TimeSpan.Zero));
        var cut = RenderAt($"/s/dykhannia/шукаю?sent={Guid.NewGuid()}");

        var facts = cut.FindAll(".skf-fact").Select(f => f.TextContent).ToList();
        Assert.Contains("Whereonline", facts);
        Assert.DoesNotContain("WhereПростір Дихання", facts);
        Assert.DoesNotContain(facts, f => f.StartsWith("To", StringComparison.Ordinal));
        Assert.NotEmpty(cut.FindAll(".skf-note"));
    }

    [Fact]
    public void GeneralForm_HasNoSpaceHead_AndWaitsForACityUnlessOnline()
    {
        FlagOn();
        SignedIn();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/шукаю");
        var cut = Render<SeekFormPage>();

        Assert.Empty(cut.FindAll(".skf-head"));
        Tap(cut, "Group");
        Tap(cut, "Tue");
        Tap(cut, "evening");
        Assert.False(cut.Find(".skf-key").HasAttribute("disabled"));
        cut.Find(".skf-key").Click();
        Assert.Empty(_client.Sent);
        Assert.Single(cut.FindAll("#skf-city-err"));

        Tap(cut, "Київ");
        Assert.Empty(cut.FindAll("#skf-city-err"));
        cut.Find(".skf-key").Click();

        var (_, target, state) = Assert.Single(_client.Sent);
        Assert.Equal(SeekTargetKind.General, target.Kind);
        Assert.Equal("kyiv", state.City);
    }

    [Fact]
    public void GeneralForm_TheCityCatalogue_AddsAChipForThePick()
    {
        FlagOn();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/шукаю?format=Group");
        var cut = Render<SeekFormPage>();

        cut.FindAll("button.skf-chip--more").Last().Click();
        cut.Find("button.skf-city").Click();

        Assert.Empty(cut.FindAll("button.skf-city"));
        Assert.Equal("true", Chips(cut, "Київ").Single().GetAttribute("aria-pressed"));
    }

    [Fact]
    public void GeneralForm_Sent_NamesTheCity_AndOffersNoSchedule()
    {
        FlagOn();
        SignedIn();
        _client.SentView = new SeekRequestSent(
            new SeekRequestDraft(null, SessionFormat.Group, SeekDays.Tuesday, PartsOfDay.Evening, null, "kyiv", null), new DateTimeOffset(2099, 1, 3, 0, 0, 0, TimeSpan.Zero));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/шукаю?sent={Guid.NewGuid()}");
        var cut = Render<SeekFormPage>();

        Assert.Contains(cut.FindAll(".skf-fact"), f => f.TextContent.Trim() == "WhereКиїв");
        Assert.Empty(cut.FindAll("a.skf-key"));
        Assert.Single(cut.FindAll("button.skf-key"));
    }

    [Fact]
    public void GeneralForm_AnUnknownCityInTheAddress_IsDropped()
    {
        FlagOn();
        SignedIn();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/шукаю?format=Group&days=2&parts=4&city=atlantis&district=podil");
        var cut = Render<SeekFormPage>();

        Assert.NotEmpty(cut.FindAll(".skf-chip"));
        Assert.Equal("false", Chips(cut, "Київ").Single().GetAttribute("aria-pressed"));
        cut.Find(".skf-key").Click();
        Assert.Empty(_client.Sent);
        Assert.Single(cut.FindAll("#skf-city-err"));
    }

    // Boards SeekFormGeneral → SeekFormDistricts → SeekFormDistrictPicked (#13955).
    [Fact]
    public void GeneralForm_ADistrictFromTheList_BecomesAChip_AndGoesWithTheRequest()
    {
        Services.AddSingleton(FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCityReference.FromJson(SeekPlacesTests.Table) as FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference);
        FlagOn();
        SignedIn();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/шукаю?format=Group&days=2&parts=4&city=kyiv");
        var cut = Render<SeekFormPage>();
        List<string> Districts() => [.. cut.FindAll(".fpc-chip").Select(c => c.TextContent.Trim())];
        Assert.Equal(["Поділ", "Печерськ", "Оболонь", "Позняки", "Another district ›", "anywhere"], Districts());

        cut.Find(".fpc-chip--more").Click();
        cut.FindAll(".fps-row").Single(r => r.TextContent.Trim() == "Троєщина").Click();

        Assert.Empty(cut.FindAll(".fps-row"));
        Assert.Equal(["Поділ", "Печерськ", "Оболонь", "Позняки", "Троєщина", "Another district ›", "anywhere"], Districts());
        Assert.Equal("Троєщина", Assert.Single(cut.FindAll(".fpc-chip[aria-checked='true']")).TextContent.Trim());
        cut.Find(".skf-key").Click();
        Assert.Equal("troieshchyna", Assert.Single(_client.Sent).State.District);
    }

    [Fact]
    public void SpaceForm_ACityInTheAddress_IsNotCarried()
    {
        FlagOn();
        SignedIn();
        var cut = RenderAt("/s/dykhannia/шукаю?format=Group&days=2&parts=4&city=kyiv");
        cut.Find(".skf-key").Click();

        Assert.Null(Assert.Single(_client.Sent).State.City);
    }

    private sealed class FakeSeekClient : ISeekFormClient
    {
        public int Lookups { get; private set; }
        public int TeacherLookups { get; private set; }
        public List<(PlatformActorId Student, SeekFormTarget Target, SeekFormState State)> Sent { get; } = [];
        public Guid NextId { get; } = Guid.NewGuid();
        public string? Refuse { get; set; }
        public SeekRequestSent? SentView { get; set; }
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

        public SeekFormTarget General() => new(
            SeekTargetKind.General, string.Empty, string.Empty, null, null, null, null, null,
            [new SeekDisciplineChip("Hatha", "Хатха"), new SeekDisciplineChip("Yin", "Інь-йога")]);

        public Task<Guid> SendAsync(PlatformActorId student, SeekFormTarget target, SeekFormState state, CancellationToken cancellationToken)
        {
            if (Refuse is { } code)
                throw new InvalidOperationException(code);
            Sent.Add((student, target, state));
            return Task.FromResult(NextId);
        }

        public Task<SeekRequestSent?> GetSentAsync(PlatformActorId student, Guid requestId, SeekFormTarget target, CancellationToken cancellationToken)
        {
            SentAsked = requestId;
            return Task.FromResult(student == Viewer ? SentView : null);
        }
    }
}
