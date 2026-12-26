using FlowOS.Web.SEO;
using FlowOS.Web.SEO.SocialCards;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using System.Security.Claims;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class PractitionerPublicProfileAuraTests : FlowOSTestContext
{
    private readonly FakePublicProfileClient _client = new();
    private readonly FakePersonAvatarClient _avatars = new();
    private readonly FakePublicScheduleClient _schedule = new();
    private readonly RecordingFollowClient _follow = new();
    private readonly FixedConducted _conducted = new();

    public PractitionerPublicProfileAuraTests()
    {
        Services.AddSingleton<IPractitionerClient>(_client);
        Services.AddSingleton<IPersonAvatarClient>(_avatars);
        Services.AddSingleton<IFollowClient>(_follow);
        Services.AddSingleton<Microsoft.AspNetCore.Authentication.IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.AddSingleton<Microsoft.Extensions.Options.IOptions<FlowOS.Modules.Telegram.Application.PlatformTelegramBotOptions>>(
            Microsoft.Extensions.Options.Options.Create(new FlowOS.Modules.Telegram.Application.PlatformTelegramBotOptions()));
        Services.AddSingleton<IPublicScheduleClient>(_schedule);
        Services.AddSingleton<IConductedClassesClient>(_conducted);
    }

    private sealed class FixedConducted : IConductedClassesClient
    {
        public int Count { get; set; }

        public Task<int> CountAsync(Guid actorId, CancellationToken cancellationToken) => Task.FromResult(Count);
    }

    // #10318 (boards PublicProfile, DeskPublic) — «Проведено 48 занять на FlowOS» under the fact sentence, on the phone head and the desktop head; the Ukrainian count form follows the number; nothing at all while the teacher has held none.
    [Theory]
    [InlineData(48, "Проведено 48 занять на FlowOS")]
    [InlineData(1, "Проведено 1 заняття на FlowOS")]
    [InlineData(3, "Проведено 3 заняття на FlowOS")]
    public void TrustLine_SaysHowManyClassesWereHeld_OnThePhoneAndTheDesktop(int held, string line)
    {
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("uk");
        _conducted.Count = held;
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(line, cut.Find(".pub-hero-held").TextContent.Trim());
            Assert.Equal(line, cut.Find(".pub-desk-held").TextContent.Trim());
        });
    }

    // #13497 (boards PublicProfile, DeskPublic, owner 2026-12-25) — without a photo the page shows the camera alone: the caption was a drawing note.
    // #13555 (D39-G3) — the photos of /p are flipped with a swipe on the hero, as on a space page.
    [Fact]
    public void ASwipeOnTheHero_FlipsThePhoto()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood") with { GalleryRefs = ["one.jpg", "two.jpg"] };

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pub-hero-dot").Count));

        cut.Find(".pub-hero-screen").TouchStart(new Microsoft.AspNetCore.Components.Web.TouchEventArgs { Touches = [new() { ClientX = 200, ClientY = 300 }] });
        cut.Find(".pub-hero-screen").TouchEnd(new Microsoft.AspNetCore.Components.Web.TouchEventArgs { ChangedTouches = [new() { ClientX = 80, ClientY = 310 }] });

        Assert.StartsWith("/media/two.jpg", cut.Find("img.pub-hero-photo").GetAttribute("src"));
    }

    [Fact]
    public void WithoutAPhoto_TheHeroAndTheDesktopFrameShowTheIconAlone()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".pub-hero-photo--none svg"));
            Assert.NotEmpty(cut.FindAll(".pub-desk-photo-none svg"));
        });
        Assert.Empty(cut.FindAll(".pub-hero-photo--none span"));
        Assert.Empty(cut.FindAll(".pub-desk-photo-none span"));
    }

    [Fact]
    public void TrustLine_IsAbsent_WhenNoClassWasHeld()
    {
        _conducted.Count = 0;
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-hero-meta")));
        Assert.Empty(cut.FindAll(".pub-hero-held"));
        Assert.Empty(cut.FindAll(".pub-desk-held"));
    }

    // #12528 (board PublicProfilePlans) — the hero key «Плани» stands between «Галерея» and «Зв'язок» only when the teacher has a plan anyone may start,
    // reads the TEACHER's plans, and opens the list; `?plan={slug}` on the real page opens that plan's sheet.
    private sealed class OnePlan : FlowOS.Web.LearningPaths.IPlanStartClient
    {
        public List<FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner> Asked { get; } = [];

        public Task<IReadOnlyList<FlowOS.Web.LearningPaths.PublicPlanView>> GetPlansAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, CancellationToken cancellationToken)
        {
            Asked.Add(owner);
            return Task.FromResult<IReadOnlyList<FlowOS.Web.LearningPaths.PublicPlanView>>(
                [new(Guid.NewGuid(), "basics", "Vinyasa basics", FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathForm.Steps, "Vinyasa", null, 0, null, 0, [])]);
        }

        public Task<Guid> StartAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid planId, PlatformActorId student, CancellationToken cancellationToken) =>
            Task.FromResult(Guid.NewGuid());
    }

    [Fact]
    public void PlansKey_OpensTheTeachersPublishedPlans_AndAPlanAddressOpensItsSheet()
    {
        var plans = new OnePlan();
        Services.AddSingleton<FlowOS.Web.LearningPaths.IPlanStartClient>(plans);
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        Services.GetRequiredService<NavigationManager>().NavigateTo("/p/slug?plan=basics");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=public-plan-start]")));
        var key = cut.FindAll("a.pub-hero-section").Single(a => a.TextContent.Contains("Plans", StringComparison.Ordinal));
        Assert.Equal("/p/slug?sheet=learning", key.GetAttribute("href"));
        Assert.Equal(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner.Practitioner(new PlatformActorId(_client.Profile.ActorId)), Assert.Single(plans.Asked.Distinct()));
    }

    [Fact]
    public void NoPlan_NoPlansKey()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-hero-meta")));
        Assert.DoesNotContain(cut.FindAll("a.pub-hero-section"), a => a.GetAttribute("href")!.Contains("sheet=learning", StringComparison.Ordinal));
    }

    private sealed class RecordingFollowClient : IFollowClient
    {
        public bool Following { get; set; }
        public List<(PlatformActorId Follower, PlatformActorId Followed, bool Follow)> Sets { get; } = [];

        public Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingStudioAsync(PlatformActorId student, TenantId studio, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingStudioAsync(PlatformActorId student, TenantId studio, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken) => Task.FromResult(Following);
        public Task SetFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, bool follow, CancellationToken cancellationToken)
        {
            Sets.Add((follower, followed, follow));
            Following = follow;
            return Task.CompletedTask;
        }
        public Task<bool> FollowsAnyoneAsync(PlatformActorId follower, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    // #8387 (D13-P4) — the hero's meta line names what the practitioner teaches; the nebula that used to
    // paint the discipline's element behind an avatar is gone with the avatar (board PublicProfile).
    [Theory]
    [InlineData("wood")]
    [InlineData("fire")]
    [InlineData("earth")]
    [InlineData("metal")]
    [InlineData("water")]
    public void HeroMeta_NamesTheDiscipline(string element)
    {
        var discipline = element.Substring(0, 1).ToUpper() + element.Substring(1);
        _client.Profile = MakeProfile("slug", discipline, element);

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.Contains(discipline, cut.Find(".pub-hero-meta").TextContent));
    }


    // D52-V1 (#10025) — under the h1 stands one sentence, the same on the phone head and the desktop head; with no nearest class it ends at the city.
    [Fact]
    public void FactSentence_EndsAtTheCity_WithNoNearestClass_AndIsTheSameOnThePhoneAndTheDesktop()
    {
        _client.Profile = new PublicPractitionerProfileDto(Guid.NewGuid(), Guid.NewGuid(), "Teacher Daria", "slug",
            [new DisciplineDto("Vinyasa", "Wood", "Wood")], [], null, City: "Київ");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Vinyasa, Київ.", cut.Find(".pub-hero-meta").TextContent.Trim());
            Assert.Equal("Vinyasa, Київ.", cut.Find(".pub-desk-sub").TextContent.Trim());
        });
    }

    // D49-D4 (#9311, board TeachDiscPublic) — «Веду»: the starred first with the year, the rest, an own one marked «своя»,
    // «Для кого», «Освіта й сертифікати» as rows. A teacher who wrote none of it keeps the meta line alone.
    [Fact]
    public void Teaching_ShowsTheStarredFirstWithTheYear_TheOwnMark_TheAudiences_AndTheCredentialRows()
    {
        _client.Profile = new PublicPractitionerProfileDto(Guid.NewGuid(), Guid.NewGuid(), "Teacher Daria", "slug",
        [
            new DisciplineDto("Hatha", "Earth", "Earth"),
            new DisciplineDto("Vinyasa", "Wood", "Wood", IsMain: true, SinceYear: 2012, Credential: "RYT-200 <b>x</b>"),
            new DisciplineDto("Acroyoga for pairs", "movement-body", "Earth", IsOwn: true),
        ], [], null, Audiences: ["audience.beginners", "audience.children"]);

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        // The phone page and the desktop «Про мене» tab both carry the section; the first is the phone's.
        cut.WaitForAssertion(() =>
        {
            var section = cut.FindAll(".pub-teach")[0];
            var chips = section.QuerySelectorAll(".pub-teach-chips")[0];
            Assert.Contains("★", chips.TextContent);
            Assert.Contains("2012", chips.TextContent);
            Assert.Contains("Acroyoga for pairs", section.TextContent);
            Assert.Single(section.QuerySelectorAll(".pub-teach-own"));
            Assert.Equal(2, section.QuerySelectorAll(".pub-teach-chip--plain").Length);
            var row = Assert.Single(section.QuerySelectorAll(".pub-teach-row"));
            Assert.Contains("RYT-200", row.TextContent);
            Assert.Empty(section.QuerySelectorAll("b"));
        });
    }

    [Fact]
    public void Teaching_IsAbsent_ForAProfileWithNoneOfIt()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".pub-hero-screen"));
            Assert.Empty(cut.FindAll(".pub-teach"));
        });
    }

    // #2189: the Follow toggle is auth-gated — a viewer the page has NO authentication state for never sees it
    // (a guest, who does have one, sees it since #7319 3a-2: the next tests). The hero
    // itself renders (the positive half), or an empty result would pass for a page that failed to render.
    [Fact]
    public void FollowButton_Absent_WhenAnonymous()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".pub-hero-screen"));
            Assert.Empty(cut.FindAll(".pub-hero-fav"));
        });
    }

    // #12603 (boards PublicProfileGift, DeskPublicGift) — the key «Подарунок» and the tab stand only for a teacher with a plan sold as a gift; the key opens the sheet, the tab holds the same rows.
    private static readonly FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipPlanDto GiftPlan =
        new(Guid.NewGuid(), "Basic", 4, false, 30, 80000, true, FlowOS.Modules.Memberships.Domain.ValueObjects.PlanScope.Group, GiftValidMonths: 6);

    private void SellsAsGift(Guid teacher)
    {
        var gifts = NSubstitute.Substitute.For<FlowOS.Web.Memberships.ITeacherGiftClient>();
        NSubstitute.SubstituteExtensions.Returns(
            gifts.GetGiftablePlansAsync(new PlatformActorId(teacher), NSubstitute.Arg.Any<CancellationToken>()),
            Task.FromResult<IReadOnlyList<FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipPlanDto>>([GiftPlan]));
        Services.AddSingleton(gifts);
    }

    [Fact]
    public void GiftKeyAndTab_StandBeforeContact_AndOpenTheTeachersGiftPlans()
    {
        var profile = MakeProfile("slug", "Vinyasa", "wood") with { SocialLinks = [new SocialLinkDto("Telegram", "https://t.me/teacher")] };
        _client.Profile = profile;
        SellsAsGift(profile.ActorId);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/p/slug?tab=gift");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("a[href='/p/slug?sheet=gifts']")));
        var html = cut.Markup;
        Assert.True(html.IndexOf("/p/slug?sheet=gifts", StringComparison.Ordinal) < html.IndexOf("/p/slug#pub-contact", StringComparison.Ordinal));
        Assert.True(html.IndexOf("/p/slug?tab=gift", StringComparison.Ordinal) < html.IndexOf("/p/slug?tab=contact", StringComparison.Ordinal));
        Assert.Equal($"/p/slug/buy/{GiftPlan.Id}", Assert.Single(cut.FindAll("[data-testid='teacher-gift-tab'] .tg-row")).GetAttribute("href"));
        Assert.Empty(cut.FindAll("[data-testid='teacher-gift-plans']"));
    }

    [Fact]
    public void GiftSheet_OpensAtItsAddress()
    {
        var profile = MakeProfile("slug", "Vinyasa", "wood");
        _client.Profile = profile;
        SellsAsGift(profile.ActorId);
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.GetRequiredService<NavigationManager>().NavigateTo("/p/slug?sheet=gifts");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='teacher-gift-plans'] .tg-row")));
    }

    [Fact]
    public void GiftKeyAndTab_AreAbsent_WhenNothingIsSoldAsAGift()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        Services.GetRequiredService<NavigationManager>().NavigateTo("/p/slug?tab=gift");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-hero-screen")));
        Assert.Empty(cut.FindAll("a[href='/p/slug?sheet=gifts']"));
        Assert.Empty(cut.FindAll("a[href='/p/slug?tab=gift']"));
        Assert.Empty(cut.FindAll("[data-testid='teacher-gift-tab']"));
    }

    private IRenderedComponent<PractitionerPublicProfilePage> RenderAs(ClaimsPrincipal viewer, string query = "")
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost/p/slug{query}");
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(viewer)))
            .AddChildContent<PractitionerPublicProfilePage>(cps => cps.Add(p => p.Slug, "slug")));
        return cut.FindComponent<PractitionerPublicProfilePage>();
    }

    private static ClaimsPrincipal Guest() => new(new ClaimsIdentity());

    private static ClaimsPrincipal SignedIn(Guid actor) =>
        new(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, actor.ToString())], "test"));

    // D52-P9: the owner on their own page — the hero photo is a shortcut to the gallery editor; for anyone else it is a plain photo.
    [Fact]
    public void HeroPhoto_IsAShortcutToTheGalleryEditor_ForTheOwnerOnly()
    {
        SetupIntent(taken: false);
        var profile = MakeProfile("slug", "Vinyasa", "wood") with { GalleryRefs = ["g.one", "g.two"] };
        _client.Profile = profile;

        var owner = RenderAs(SignedIn(profile.ActorId));
        owner.WaitForAssertion(() => Assert.NotEmpty(owner.FindAll(".pub-hero-edit")));
        Assert.Equal("/practitioner/profile/edit?active=gallery&from=public", owner.Find(".pub-hero-edit").GetAttribute("href"));
        Assert.Equal("/practitioner/profile/edit?active=gallery&from=public", owner.Find(".pub-desk-photo-edit").GetAttribute("href"));
    }

    [Fact]
    public void HeroPhoto_HasNoShortcut_ForAnotherSignedInViewer()
    {
        SetupIntent(taken: false);
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood") with { GalleryRefs = ["g.one"] };

        var other = RenderAs(SignedIn(Guid.NewGuid()));
        other.WaitForAssertion(() => Assert.NotEmpty(other.FindAll(".pub-hero-screen")));
        Assert.Empty(other.FindAll(".pub-hero-edit"));
        Assert.Empty(other.FindAll(".pub-desk-photo-edit"));
    }

    // D52-P10 (boards PublicProfileOwnDraft / …OwnSuspended): a profile that is not Active has no public page, but its OWNER sees it as it will look, with the
    // dashed note at the foot; a draft carries «Опублікувати», a suspended one does not (it is not the owner's to lift). Nobody else gets the page.
    private PractitionerProfileDto OwnProfileOf(Guid actor, string status) =>
        new(Guid.NewGuid(), actor, "Teacher Daria", "slug", status, [new DisciplineDto("Vinyasa", "Yoga", "Wood")], ["g.one"], "Київ", null, new DateTimeOffset(2031, 3, 12, 0, 0, 0, TimeSpan.Zero));

    [Fact]
    public void ADraftProfile_IsSeenByItsOwner_WithTheNoteAndThePublishKey_AndNoShare()
    {
        SetupIntent(taken: false);
        var actor = Guid.NewGuid();
        _client.OwnProfile = OwnProfileOf(actor, "Draft");

        var cut = RenderAs(SignedIn(actor));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-own-note")));
        Assert.NotEmpty(cut.FindAll(".pub-hero-foot-note .pub-own-note"));
        Assert.NotEmpty(cut.FindAll(".pub-desk-foot-note .pub-own-note"));
        Assert.NotEmpty(cut.FindAll(".pub-own-note .flow-btn-publish"));
        Assert.Empty(cut.FindAll(".pub-hero-share, .pub-desk-share"));
        Assert.Empty(cut.FindAll(".pub-hero-book, .pub-desk-book"));
    }

    [Fact]
    public void ANonPublicProfile_IsNotFound_ForAnyoneButItsOwner()
    {
        SetupIntent(taken: false);
        _client.OwnProfile = OwnProfileOf(Guid.NewGuid(), "Draft");

        var stranger = RenderAs(SignedIn(Guid.NewGuid()));
        stranger.WaitForAssertion(() => Assert.NotEmpty(stranger.FindAll(".pub-not-found")));
        Assert.Empty(stranger.FindAll(".pub-own-note"));

        var guest = RenderAs(Guest());
        guest.WaitForAssertion(() => Assert.NotEmpty(guest.FindAll(".pub-not-found")));
    }

    [Fact]
    public void ThePublishKey_ActivatesTheOwnersProfile()
    {
        SetupIntent(taken: false);
        var actor = Guid.NewGuid();
        var own = OwnProfileOf(actor, "Draft");
        _client.OwnProfile = own;

        var cut = RenderAs(SignedIn(actor));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-own-note .flow-btn-publish")));

        cut.FindAll(".pub-own-note .flow-btn-publish")[0].Click();

        cut.WaitForAssertion(() => Assert.Equal([new PractitionerProfileId(own.Id)], _client.Activated));
    }

    // D52-K14 (N1, N2; boards PublicProfileNeu, DeskSpaceBookNeu, NeuControls): «Поділитися» and «В обране» are round raised keys, not a glyph and an outlined pill. On the photo
    // of the phone page they take the media shadow; on the panel of the desk frame they lie on its own face. «В обране» is a pill with its words on it (#11426).
    [Fact]
    public void ShareAndFavourite_AreRoundRaisedKeys_TheFavouriteAHeartNamedByItsLabel()
    {
        SetupIntent(taken: false);
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood") with { GalleryRefs = ["g.one"] };

        var cut = RenderAs(SignedIn(Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-hero-fav")));
        Assert.Contains("flow-round-key--media", cut.Find(".pub-hero-share").ClassName);
        Assert.DoesNotContain("flow-round-key--media", cut.Find(".pub-desk-share").ClassName);
        Assert.Contains("flow-round-key", cut.Find(".pub-desk-share").ClassName);
        // The desktop «‹» lies on the panel with the share (not on the photo), so it takes the panel's shadow, not the photo's.
        Assert.Contains("flow-round-key", cut.Find(".pub-desk-back").ClassName);
        Assert.DoesNotContain("flow-round-key--media", cut.Find(".pub-desk-back").ClassName);
        foreach (var fav in cut.FindAll(".pub-hero-fav, .pub-desk-fav"))
        {
            // #11426 — the follow control is a pill with its words on its face (boards SpacePublic, PublicProfile), not a round heart.
            Assert.DoesNotContain("flow-round-key", fav.ClassName);
            Assert.Equal("false", fav.GetAttribute("aria-pressed"));
            Assert.False(string.IsNullOrWhiteSpace(fav.TextContent));
            Assert.Empty(fav.QuerySelectorAll("svg"));
        }
    }

    // The sign of the tap (follow-intent.js): the tap leaves a short-lived mark in the browser, the return reads it once.
    // `taken` is what the page finds when it looks — true only for a browser where THIS visitor tapped.
    private BunitJSModuleInterop SetupIntent(bool taken)
    {
        var module = JSInterop.SetupModule($"./js/follow-intent.js?v={FlowOS.Web.AssetVersion.Current}");
        module.SetupVoid("mark", _ => true).SetVoidResult();
        module.Setup<bool>("take", _ => true).SetResult(taken);
        return module;
    }

    // #7319 3a-2 (board PublicLoginFollow, D52-S10; the pattern of D19-R4, purchase → sign-in → payment) — the button is drawn on the board for everyone, a guest
    // included; its tap leaves the mark and opens the sheet of ways titled by the ACTION, with the person on a card (the
    // name is not declined, D52-E5), and every way returns to `?follow=1`. Nothing of the sheet is on the page before the tap.
    [Fact]
    public void FollowButton_ShownToAGuest_AndItsTapMarksTheIntent_AndOpensTheSheetTitledByTheAction()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        var intent = SetupIntent(taken: false);

        var cut = RenderAs(Guest());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-hero-fav")));
        Assert.Empty(cut.FindAll(".ws-rows"));
        Assert.Empty(intent.Invocations);

        cut.Find(".pub-hero-fav").Click();

        Assert.Equal("slug", Assert.Single(intent.Invocations["mark"]).Arguments[0]);
        Assert.Equal("Sign in to add to favorites", cut.Find(".ws-title").TextContent);
        Assert.Equal(_client.Profile!.DisplayName, cut.Find(".ws-person-name").TextContent);
        Assert.Equal("/p/slug?follow=1", cut.Find(".ws-row[data-passkey=sign-in]").GetAttribute("data-return-url"));
        Assert.Empty(_follow.Sets);
    }

    // D52-S10 — the action finishes after sign-in: the visitor returns with `follow=1`, now signed in, and the browser still
    // holds the mark of his tap; the teacher is followed and the marker is dropped so a reload does not repeat it.
    [Fact]
    public void ReturningSignedIn_WithTheMarkerAndTheTapsMark_FinishesTheFollow_AndDropsTheMarker()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        SetupIntent(taken: true);
        var viewer = Guid.NewGuid();

        var cut = RenderAs(SignedIn(viewer), "?follow=1");

        cut.WaitForAssertion(() => Assert.Single(_follow.Sets));
        var (follower, followed, follow) = _follow.Sets[0];
        Assert.Equal(viewer, follower.Value);
        Assert.Equal(_client.Profile!.ActorId, followed.Value);
        Assert.True(follow);
        cut.WaitForAssertion(() => Assert.Equal("http://localhost/p/slug", Services.GetRequiredService<NavigationManager>().Uri));
    }

    // QA's review of #8911 — a LINK must never follow anyone. The same signed-in visitor, the same `?follow=1`, but the
    // browser holds no mark of a tap (the address came in a mail, a chat, a page that is not ours): nothing is followed,
    // and the marker is dropped all the same. This is the control that gives the test above its meaning.
    [Fact]
    public void ReturningSignedIn_WithTheMarkerButNoTapsMark_FollowsNobody_AndStillDropsTheMarker()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        var intent = SetupIntent(taken: false);

        var cut = RenderAs(SignedIn(Guid.NewGuid()), "?follow=1");

        cut.WaitForAssertion(() => Assert.Equal("http://localhost/p/slug", Services.GetRequiredService<NavigationManager>().Uri));
        Assert.Single(intent.Invocations["take"]);
        Assert.Empty(_follow.Sets);
    }

    // Seen live (#7319): the profile and the viewer are resolved after the page's FIRST render, so a resumption that looked
    // only on the first render found `_canFollow` still false and never acted — the marker stayed in the address and
    // nothing was followed. Here the profile arrives after the first render; the follow still finishes, once.
    [Fact]
    public void ReturningSignedIn_WhenTheProfileArrivesAfterTheFirstRender_StillFinishesTheFollowOnce()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        _client.Gate = new TaskCompletionSource();
        var intent = SetupIntent(taken: true);

        var cut = RenderAs(SignedIn(Guid.NewGuid()), "?follow=1");
        Assert.Empty(_follow.Sets);

        _client.Gate.SetResult();

        cut.WaitForAssertion(() => Assert.Single(_follow.Sets));
        cut.WaitForAssertion(() => Assert.Equal("http://localhost/p/slug", Services.GetRequiredService<NavigationManager>().Uri));
        Assert.Single(intent.Invocations["take"]);
    }

    // Without the marker a signed-in visit looks for nothing and follows nothing — the mark is not even read.
    [Fact]
    public void SignedIn_WithoutTheMarker_FollowsNothing_AndReadsNoMark()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        var intent = SetupIntent(taken: true);

        var cut = RenderAs(SignedIn(Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-hero-fav")));
        Assert.Empty(_follow.Sets);
        Assert.Empty(intent.Invocations);
    }

    // A resumption never UNfollows: a person already in «Обраному» who comes back with the marker and the mark stays there.
    [Fact]
    public void ReturningSignedIn_AlreadyFollowing_WithTheMarker_DoesNotUnfollow()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        SetupIntent(taken: true);
        _follow.Following = true;

        var cut = RenderAs(SignedIn(Guid.NewGuid()), "?follow=1");

        cut.WaitForAssertion(() => Assert.Equal("http://localhost/p/slug", Services.GetRequiredService<NavigationManager>().Uri));
        Assert.Empty(_follow.Sets);
        Assert.True(_follow.Following);
    }

    // A guest who arrives with the marker (the sign-in was not completed) is a guest still: nothing is followed, and his mark
    // is not spent — the return that follows a real sign-in will need it.
    [Fact]
    public void Guest_WithTheMarker_FollowsNothing_AndSpendsNoMark()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        var intent = SetupIntent(taken: true);

        var cut = RenderAs(Guest(), "?follow=1");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-hero-fav")));
        Assert.Empty(_follow.Sets);
        Assert.Empty(cut.FindAll(".ws-rows"));
        Assert.Empty(intent.Invocations);
    }

    // #2450 — the Share key must actually do something (native share / clipboard copy), not silently
    // no-op. #8387 — it lives in the hero's transparent header now, as a glyph with an accessible name.
    [Fact]
    public void ShareButton_InvokesTheShareModule()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        var shareModule = JSInterop.SetupModule($"./js/share.js?v={FlowOS.Web.AssetVersion.Current}");
        shareModule.Setup<string>("shareOrCopy", _ => true).SetResult("copied");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-hero-share")));
        Assert.False(string.IsNullOrWhiteSpace(cut.Find(".pub-hero-share").GetAttribute("aria-label")));
        cut.Find(".pub-hero-share").Click();

        cut.WaitForAssertion(() => shareModule.VerifyInvoke("shareOrCopy"));
    }

    // #8387 (D13-P1) — the hero opens on the photo the practitioner chose as the main one.
    // D52-P7 (DEC-177): the gallery's order is the cover — the hero is the FIRST photo, and nothing else designates one.
    [Fact]
    public void HeroPhoto_IsTheFirstPhotoOfTheGallery()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood") with { GalleryRefs = ["g.first", "g.second"] };

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.Equal("/media/g.first?variant=medium&r=2", cut.Find(".pub-hero-photo").GetAttribute("src")));
    }

    // #7319 layer 1 (D13-P1, D19-S5) — one dot per photo, the main photo first and current; a tap shows another.
    [Fact]
    public void HeroPager_HasOneDotPerPhoto_InTheGalleryOrder_AndATapChangesThePhoto()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood") with { GalleryRefs = ["g.first", "g.second", "g.third"] };

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pub-hero-dot").Count));
        Assert.Equal("tablist", cut.Find(".pub-hero-dots").GetAttribute("role"));
        Assert.Equal("true", cut.FindAll(".pub-hero-dot")[0].GetAttribute("aria-selected"));
        Assert.Equal("/media/g.first?variant=medium&r=2", cut.Find(".pub-hero-photo").GetAttribute("src"));

        cut.FindAll(".pub-hero-dot")[2].Click();

        Assert.Equal("/media/g.third?variant=medium&r=2", cut.Find(".pub-hero-photo").GetAttribute("src"));
        Assert.Equal("true", cut.FindAll(".pub-hero-dot")[2].GetAttribute("aria-selected"));
        Assert.Equal("false", cut.FindAll(".pub-hero-dot")[0].GetAttribute("aria-selected"));
    }

    // One photo (or none) is not a pager: the board draws dots only where there is somewhere to go.
    [Fact]
    public void HeroPager_IsAbsent_WithASinglePhoto()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood") with { GalleryRefs = ["g.only"] };

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.Equal("/media/g.only?variant=medium&r=2", cut.Find(".pub-hero-photo").GetAttribute("src")));
        Assert.Empty(cut.FindAll(".pub-hero-dots"));
    }

    // The board's empty-photo state: a placeholder, never an <img> with nothing behind it. The person's own
    // avatar is no longer drawn on the page (the board has none) but still feeds the share card (og:image).
    [Fact]
    public void HeroPhoto_ShowsThePlaceholder_WhenThereIsNoPhoto()
    {
        var actorId = Guid.NewGuid();
        _client.Profile = new PublicPractitionerProfileDto(
            Guid.NewGuid(), actorId, "Teacher", "slug",
            [new DisciplineDto("Vinyasa", "Yoga", "Wood")], [], null);
        _avatars.Faces[actorId] = "p.abc.def";

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".pub-hero-photo--none"));
            Assert.Empty(cut.FindAll("img.pub-hero-photo"));
        });
    }

    // #5452 — component-canon §4a's standalone foot-action dock: present only while there is a
    // session to book. #5495 — and what it DOES is the point of the assertion, not that it exists:
    // the previous test asserted an href of "/p/slug#pub-sessions", which is a scroll, and would have
    // stayed green through a relabel, through a sheet, and through doing nothing at all.
    //
    // The contract asserted here is "the FIRST row", not "the earliest DateTimeOffset in the list":
    // ordering by StartUtc is GetUpcomingClassesByInstructorAsync's job, asserted by
    // PublicScheduleClientUpcomingByInstructorTests — which #5495 had to WRITE, because until then
    // nothing tested that ordering at all and this comment would have been claiming coverage that did
    // not exist. The page deliberately does not re-sort, so the second session below is dated earlier:
    // if the page ever started picking by date instead of by position, that would be a second,
    // disagreeing source of truth, and this test says so.
    [Fact]
    public void StickyCta_BooksTheFirstSession_RatherThanScrollingToTheList()
    {
        var soonest = Guid.NewGuid();
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        _schedule.Sessions.Add(new PublicPractitionerSessionDto(
            soonest, "synteza", "Синтез", "Hatha ранкова",
            DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1)));
        _schedule.Sessions.Add(new PublicPractitionerSessionDto(
            Guid.NewGuid(), "prostir", "Простір Йоги", "Yin вечірня",
            DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(3)));

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".pub-hero-book"));
            Assert.Equal($"/p/slug?book={soonest}", cut.Find(".pub-hero-book").GetAttribute("href"));
        });
    }

    // #5495 — the other half of the reversal, and the half that makes booking-on-one-tap survivable:
    // a CTA that picks a class for the visitor must SAY which class, or it is a trap rather than a
    // shortcut. Asserted against the row's own meta string instead of re-formatting the date here —
    // the spec's claim is that the two are matchable by eye, which a second copy of the format string
    // would not test.
    [Fact]
    public void StickyCta_NamesTheSessionItBooks()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        _schedule.Sessions.Add(new PublicPractitionerSessionDto(
            Guid.NewGuid(), "synteza", "Синтез", "Hatha ранкова",
            DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1)));

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-hero-book")));

        // #6745 / D52-X99 — the row's lead fact is its time, the same HH:mm the CTA names.
        var when = cut.Find("#pub-sessions .sbd-time").TextContent.Trim();
        Assert.NotEmpty(when);
        Assert.Contains(when, cut.Find(".pub-hero-book").TextContent);
    }

    private static readonly TrialClassPolicyResult FreeTrial = new(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null);
    private static readonly TrialClassPolicyResult DiscountedTrial = new(Enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks: 10000);

    private void AddSession(string? studioSlug, TrialClassPolicyResult? trial, int dayOffset, long? priceKopecks = 35000) =>
        _schedule.Sessions.Add(new PublicPractitionerSessionDto(
            Guid.NewGuid(), studioSlug, studioSlug is null ? null : $"Studio {studioSlug}", "Hatha",
            DateTimeOffset.UtcNow.AddDays(dayOffset), DateTimeOffset.UtcNow.AddDays(dayOffset).AddHours(1),
            trial, priceKopecks));

    private IRenderedComponent<PractitionerPublicProfilePage> RenderSessions()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pub-sessions .sbd-row")));
        return cut;
    }

    // #7319 3b-2 (D52-S3) — a studio class books in the sheet over this page; the studio-less door keeps its own address.
    [Fact]
    public void SessionRows_OfAStudioClassOpenTheSheetOverThePage_AndAStudioLessOneKeepsItsDoor()
    {
        AddSession("synteza", null, 1);
        AddSession(null, null, 2, priceKopecks: null);

        var cut = RenderSessions();

        var rows = cut.FindAll("#pub-sessions .sbd-row");
        Assert.Equal($"/p/slug?book={_schedule.Sessions[0].SlotId}", rows[0].GetAttribute("href"));
        Assert.Equal($"/events/{_schedule.Sessions[1].SlotId}/book", rows[1].GetAttribute("href"));
    }

    // #7319 3b-3 — the page narrows beside the panel only while a sheet stands over it (control: no `book`, no panel class).
    [Fact]
    public void TheDeskFrame_NarrowsBesideThePanelOnlyWhileASheetStands()
    {
        AddSession("synteza", null, 1);
        var cut = RenderSessions();

        Assert.Empty(cut.FindAll(".pub-desk--panel"));
    }

    // A class this person does not teach names no sheet: the address is ignored, the page stands as it does without it.
    [Fact]
    public void AnAddressNamingAClassThePersonDoesNotTeach_ShowsNoSheet()
    {
        AddSession("synteza", null, 1);
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo($"/p/slug?book={Guid.NewGuid()}");

        var cut = RenderSessions();

        Assert.Empty(cut.FindAll(".bk-sheet-page"));
    }

    // #6745 — the offer is said once on the heading line, never per row, when every studio agrees.
    [Fact]
    public void Sessions_WithTheSameOfferAtEveryStudio_ShowOneHeadingBadgeAndNoRowPills()
    {
        AddSession("synteza", FreeTrial, 1);
        AddSession("synteza", FreeTrial, 2);
        AddSession("prostir", FreeTrial, 3);

        var cut = RenderSessions();

        Assert.Single(cut.FindAll(".pub-sessions-head .pub-sessions-trial"));
        Assert.Empty(cut.FindAll(".pub-session-trial"));
    }

    // #6745 — a studio-less row (#6676) carries no offer and must not veto the heading badge.
    [Fact]
    public void Sessions_WithAStudioLessRowAmongOfferingStudios_StillShowOneHeadingBadge()
    {
        AddSession("synteza", DiscountedTrial, 1);
        AddSession(null, null, 2, priceKopecks: null);

        var cut = RenderSessions();

        Assert.Single(cut.FindAll(".pub-sessions-trial"));
        Assert.Empty(cut.FindAll(".pub-session-trial"));
    }

    // #6745 — a heading badge would promise a deal on rows that have none, so a mixed list drops it
    // and marks only the rows that do have an offer.
    [Fact]
    public void Sessions_WithAnOfferingAndANonOfferingStudio_HaveNoHeadingBadgeAndMarkOnlyTheOfferingRow()
    {
        AddSession("synteza", FreeTrial, 1);
        AddSession("prostir", null, 2);
        AddSession(null, null, 3, priceKopecks: null);

        var cut = RenderSessions();

        Assert.Empty(cut.FindAll(".pub-sessions-trial"));
        Assert.Single(cut.FindAll(".pub-session-trial"));
    }

    [Fact]
    public void Sessions_WithDifferentOffersAcrossStudios_HaveNoHeadingBadgeAndMarkBothRows()
    {
        AddSession("synteza", FreeTrial, 1);
        AddSession("prostir", DiscountedTrial, 2);

        var cut = RenderSessions();

        Assert.Empty(cut.FindAll(".pub-sessions-trial"));
        Assert.Equal(2, cut.FindAll(".pub-session-trial").Count);
    }

    [Fact]
    public void Sessions_WithNoOfferAnywhere_ShowNoTrialMarkAtAll()
    {
        AddSession("synteza", null, 1);
        AddSession(null, null, 2, priceKopecks: null);

        var cut = RenderSessions();

        Assert.Empty(cut.FindAll(".pub-sessions-trial"));
        Assert.Empty(cut.FindAll(".pub-session-trial"));
    }

    // #6745 — the heading is computed over the whole fetched list, so «show more» cannot change it.
    [Fact]
    public void Sessions_HeadingBadgeIsDecidedOverTheWholeRead_NotOverTheRowsDrawnFirst()
    {
        for (var i = 1; i <= 5; i++)
        {
            AddSession("synteza", FreeTrial, i);
        }

        AddSession("prostir", null, 6);

        var cut = RenderSessions();

        Assert.Empty(cut.FindAll(".pub-sessions-trial"));
        Assert.Equal(5, cut.FindAll(".pub-session-trial").Count);
        Assert.Equal(6, cut.FindAll("#pub-sessions .sbd-row").Count);
    }

    // D52-X99 — a row is time · title over the place · the price key; the day is the header above the group, not a column of the row.
    [Fact]
    public void SessionRow_PutsTimeFirst_TitleOverStudioInTheMiddle_AndThePriceLast()
    {
        AddSession("synteza", null, 1);
        AddSession(null, null, 2, priceKopecks: null);

        var cut = RenderSessions();

        var rows = cut.FindAll("#pub-sessions .sbd-row");
        Assert.All(rows, r =>
        {
            Assert.Equal(3, r.Children.Length);
            Assert.Contains("sbd-time", r.Children[0].ClassName);
            Assert.Contains("sbd-what", r.Children[1].ClassName);
            Assert.Contains("sbd-price", r.Children[2].ClassName);
            var what = r.Children[1].Children;
            Assert.Contains("sbd-title", what[0].ClassName);
            Assert.Contains("sbd-where", what[1].ClassName);
            Assert.DoesNotContain("·", what[0].TextContent);
        });
        Assert.Contains("Hatha", cut.Find("#pub-sessions .sbd-title").TextContent);
        Assert.NotEmpty(cut.FindAll("#pub-sessions .sbd-head"));
    }

    [Fact]
    public void StickyCta_Absent_WhenNoSessions()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-shell")));
        Assert.Empty(cut.FindAll(".pub-hero-book"));
    }

    // D52-X99 (#9873 layer 5) — the whole read is drawn: no five-row cap and no «show more» key (the strip of days is the way down the list).
    [Fact]
    public void SessionsList_ShowsTheWholeRead_WithNoCapAndNoMoreKey()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        for (var i = 0; i < 8; i++)
        {
            _schedule.Sessions.Add(new PublicPractitionerSessionDto(
                Guid.NewGuid(), "synteza", "Синтез", $"Class {i}",
                DateTimeOffset.UtcNow.AddDays(i + 1), DateTimeOffset.UtcNow.AddDays(i + 1).AddHours(1)));
        }

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.Equal(8, cut.FindAll("#pub-sessions .sbd-row").Count));
        Assert.Empty(cut.FindAll(".pub-sessions-more"));
        Assert.Equal(7, cut.FindAll("#pub-sessions .sbd-day").Count);
    }

    // How the list is drawn must not decide the CTA: the sticky CTA books the true soonest session, the first of the read.
    [Fact]
    public void StickyCta_StillBooksTheSoonestSession_WhenSessionsListIsLong()
    {
        var soonest = Guid.NewGuid();
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        _schedule.Sessions.Add(new PublicPractitionerSessionDto(
            soonest, "synteza", "Синтез", "Hatha ранкова",
            DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1)));
        for (var i = 0; i < 7; i++)
        {
            _schedule.Sessions.Add(new PublicPractitionerSessionDto(
                Guid.NewGuid(), "synteza", "Синтез", $"Class {i}",
                DateTimeOffset.UtcNow.AddDays(i + 2), DateTimeOffset.UtcNow.AddDays(i + 2).AddHours(1)));
        }

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
            Assert.Equal($"/p/slug?book={soonest}", cut.Find(".pub-hero-book").GetAttribute("href")));
    }

    private sealed class FakePublicScheduleClient : IPublicScheduleClient
    {
        public Task<FlowOS.Web.Scheduling.CatalogSchedule> GetCatalogScheduleAsync(FlowOS.Web.Scheduling.CatalogScheduleRequest request, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Scheduling.CatalogSchedule(new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>(), new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>()));

        public List<PublicPractitionerSessionDto> Sessions { get; } = [];

        public Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<AvailableSlotDto>)>((null, []));

        public Task<IReadOnlyList<PublicPractitionerSessionDto>> GetUpcomingClassesByInstructorAsync(
            Guid instructorActorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PublicPractitionerSessionDto>>(Sessions);

        public Task<(string? StudioName, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial)> GetPublicCalendarAsync(
            string tenantSlug, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PublicSlotLookup> GetSlotDetailAsync(
            string tenantSlug, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudioNapProfile?> GetStudioNapProfileAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string?> GetStudioFeedSubscribeUrlAsync(
            string tenantSlug, string webhookBaseUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // #5514, owner ruling 2026-09-10 — the practitioner's own accounts are brand keys on the
    // `pub-plate` toolbar beside «Поділитись», monochrome and icon-only, not a labelled region at the
    // foot of the page (which is what this shipped as first). Canon: docs/ui/pages/p/[slug]/spec.md →
    // Соцмережі.
    [Fact]
    public void SocialLinks_RenderOneBrandKeyPerConfiguredNetwork_OnThePlate()
    {
        _client.Profile = MakeProfile("slug", "Hatha", "earth") with
        {
            SocialLinks =
            [
                new SocialLinkDto("Instagram", "https://instagram.com/daria"),
                new SocialLinkDto("Telegram", "https://t.me/daria"),
            ]
        };

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            var keys = cut.FindAll(".pub-plate .pub-ak-social");
            Assert.Equal(2, keys.Count);
            Assert.Equal(
                ["https://instagram.com/daria", "https://t.me/daria"],
                keys.Select(k => k.GetAttribute("href")));
            // On the toolbar, not in a region of its own — the ruling's whole point.
            Assert.Empty(cut.FindAll(".pub-social-section"));
        });
    }

    // #8387 — «Зв'язок» is a hero button that jumps to this region, and the region holds ONLY the social
    // keys (Share moved to the hero header). The hero button is absent when there is nothing to jump to.
    [Fact]
    public void ContactSection_HoldsTheSocialKeys_AndTheHeroButtonJumpsToIt()
    {
        _client.Profile = MakeProfile("slug", "Hatha", "earth") with
        {
            SocialLinks =
            [
                new SocialLinkDto("Instagram", "https://instagram.com/daria"),
                new SocialLinkDto("Telegram", "https://t.me/daria"),
            ]
        };

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            var section = cut.Find("#pub-contact");
            Assert.Equal(2, section.QuerySelectorAll(".pub-ak-social").Length);
            Assert.Empty(section.QuerySelectorAll(".pub-ak-prim"));
            Assert.Contains(cut.FindAll(".pub-hero-section"), a => a.GetAttribute("href") == "/p/slug#pub-contact");
        });
    }

    // The control for the assertion above: the same page, the same render path, nothing configured — so
    // "renders two keys" cannot be an artefact of the keys rendering unconditionally. The positive half
    // is in the same read: the hero must still be there, or an empty result would pass for a page that
    // failed to render at all.
    [Fact]
    public void SocialKeys_AbsentEntirely_WhenNoNetworkIsSet()
    {
        _client.Profile = MakeProfile("slug", "Hatha", "earth");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".pub-hero-share"));
            Assert.Empty(cut.FindAll(".pub-ak-social"));
            Assert.Empty(cut.FindAll("#pub-contact"));
            Assert.DoesNotContain(cut.FindAll(".pub-hero-section"), a => a.GetAttribute("href")!.EndsWith("#pub-contact"));
        });
    }

    // An unset network must not appear as a dimmed or placeholder key — the toolbar shows what the
    // practitioner published, not the shape of the form they published it through.
    [Fact]
    public void UnsetNetworks_AreNotRenderedAsPlaceholderKeys()
    {
        _client.Profile = MakeProfile("slug", "Hatha", "earth") with
        {
            SocialLinks = [new SocialLinkDto("Viber", "https://viber.click/380671112233")]
        };

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            var key = Assert.Single(cut.FindAll(".pub-ak-social"));
            Assert.Equal("https://viber.click/380671112233", key.GetAttribute("href"));
            Assert.Single(key.QuerySelectorAll("svg"));
        });
    }

    // The key leaves the site and carries the identity claim; `rel="me"` is what a machine reads where a
    // brand mark carries recognition for a person.
    [Fact]
    public void SocialKey_OpensOffPlatform_AndCarriesTheIdentityRel()
    {
        _client.Profile = MakeProfile("slug", "Hatha", "earth") with
        {
            SocialLinks = [new SocialLinkDto("Instagram", "https://instagram.com/daria")]
        };

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            var key = Assert.Single(cut.FindAll(".pub-ak-social"));
            Assert.Equal("_blank", key.GetAttribute("target"));
            var rel = key.GetAttribute("rel")!;
            Assert.Contains("me", rel.Split(' '));
            Assert.Contains("noopener", rel);
        });
    }

    // Icon-only is the one place this page departs from icon-system.md's "icon + label", so the
    // accessible name has to be carried somewhere — and exactly once. A key with no name is
    // unreachable by a screen reader; a key whose glyph is also self-labelled announces twice.
    [Fact]
    public void SocialKey_CarriesItsAccessibleNameOnce()
    {
        _client.Profile = MakeProfile("slug", "Hatha", "earth") with
        {
            SocialLinks = [new SocialLinkDto("Instagram", "https://instagram.com/daria")]
        };

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            var key = Assert.Single(cut.FindAll(".pub-ak-social"));
            Assert.False(string.IsNullOrWhiteSpace(key.GetAttribute("aria-label")));
            Assert.Contains("Instagram", key.GetAttribute("aria-label"));
            Assert.Equal("true", key.QuerySelector("svg")!.GetAttribute("aria-hidden"));
        });
    }

    // D19-S5 — «на flowOS» under the main button is the visitor's way back to the catalog (there is no list to
    // return to, the page is opened by a link); the hero carries it, not the page.
    [Fact]
    public void HeroBrandLine_LeadsToTheCatalog()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.Equal("/practitioners", cut.Find(".pub-hero-brand").GetAttribute("href")));
    }

    // ── #7570 / D36-S1 — the desktop frame of /p (boards DeskPublic*): the head, the tabs of the BUILT sections, the open tab's panel, the foot ──

    private static PublicPractitionerSessionDto SessionOn(string title, DateTimeOffset startUtc, long? price = null, string? studio = "Простір Йоги") =>
        new(Guid.NewGuid(), studio is null ? null : "prostir", studio, title, startUtc, startUtc.AddHours(1), PriceKopecks: price);

    private PublicPractitionerProfileDto RichProfile() => MakeProfile("slug", "Vinyasa", "wood") with
    {
        Bio = "Веду віньясу з 2012.",
        GalleryRefs = ["g.one", "g.two"],
        SocialLinks = [new SocialLinkDto("Instagram", "https://www.instagram.com/maria"), new SocialLinkDto("Telegram", "https://t.me/maria")],
        City = "Київ",
    };

    [Fact]
    public void DeskFrame_TabsAreOnlyOfBuiltSections_InTheBoardsOrder_AndTheScheduleIsOpenFirst()
    {
        _client.Profile = RichProfile();
        _schedule.Sessions.Add(SessionOn("Вечірня віньяса", new DateTimeOffset(2031, 3, 12, 17, 0, 0, TimeSpan.Zero)));

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            var tabs = cut.FindAll(".pub-desk-tab");
            Assert.Equal(["sched", "about", "gallery", "contact"], tabs.Select(t => t.GetAttribute("href")!.Split("tab=")[1]));
            Assert.Equal("page", cut.Find(".pub-desk-tab[href$='tab=sched']").GetAttribute("aria-current"));
            Assert.Equal("Teacher Daria", cut.Find(".pub-desk-name").TextContent.Trim());
        });
    }

    // The control of the test above: a profile with nothing but a name has no tabs at all, and the page still renders its frame.
    [Fact]
    public void DeskFrame_AProfileWithNothingElse_HasNoTabs()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-desk-name")));
        Assert.Empty(cut.FindAll(".pub-desk-tab"));
    }

    [Fact]
    public void DeskFrame_TheScheduleRow_SaysTimeTitleStudioAndPrice_UnderItsDay_AndLeadsToTheBooking()
    {
        _client.Profile = RichProfile();
        var paid = SessionOn("Yin вечірня", new DateTimeOffset(2031, 3, 12, 17, 0, 0, TimeSpan.Zero), price: 25_000);
        var free = SessionOn("Ранкова практика", new DateTimeOffset(2031, 3, 13, 5, 0, 0, TimeSpan.Zero), studio: null);
        _schedule.Sessions.Add(paid);
        _schedule.Sessions.Add(free);

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll(".pub-desk-panel .sbd-row");
            Assert.Equal(2, rows.Count);
            Assert.Equal(2, cut.FindAll(".pub-desk-panel .sbd-head").Count);
            Assert.Equal($"/p/slug?book={paid.SlotId}", rows[0].GetAttribute("href"));
            Assert.Equal("Yin вечірня", rows[0].QuerySelector(".sbd-title")!.TextContent.Trim());
            Assert.Equal("Простір Йоги", rows[0].QuerySelector(".sbd-where")!.TextContent.Trim());
            Assert.Equal("250\u00A0₴", rows[0].QuerySelector(".sbd-price")!.TextContent.Trim());
            Assert.Contains("sbd-price--free", rows[1].QuerySelector(".sbd-price")!.ClassList);
            Assert.All(rows, r => Assert.Contains("flow-price-key", r.QuerySelector(".sbd-price")!.ClassList));   // D52-K14 N6 — the desktop row's price is the same raised key
        });
    }

    [Fact]
    public void DeskFrame_TheRequestedTabOpens_AndAnUnknownOneFallsBackToTheFirstBuiltOne()
    {
        _client.Profile = RichProfile();
        _schedule.Sessions.Add(SessionOn("Вечірня віньяса", new DateTimeOffset(2031, 3, 12, 17, 0, 0, TimeSpan.Zero)));
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/p/slug?tab=about");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("page", cut.Find(".pub-desk-tab[href$='tab=about']").GetAttribute("aria-current"));
            Assert.Equal("Веду віньясу з 2012.", cut.Find(".pub-desk-panel .pub-bio").TextContent.Trim());
            Assert.Empty(cut.FindAll(".pub-desk-panel .sbd-row"));
        });
    }

    [Fact]
    public void DeskFrame_AnUnknownTab_OpensTheFirstBuiltOne()
    {
        _client.Profile = RichProfile();
        _schedule.Sessions.Add(SessionOn("Вечірня віньяса", new DateTimeOffset(2031, 3, 12, 17, 0, 0, TimeSpan.Zero)));
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/p/slug?tab=nonsense");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-desk-panel .sbd-row")));
    }

    // «Зв'язок» (board DeskPublicContact): Telegram says «Написати», every other network «Відкрити»; the address is shown without its scheme and www.
    [Fact]
    public void DeskFrame_TheContactTab_ListsTheAccounts_WithWhatTheTapDoes()
    {
        _client.Profile = RichProfile();
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/p/slug?tab=contact");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll(".pub-desk-contact");
            Assert.Equal(2, rows.Count);
            Assert.Equal("instagram.com/maria", rows[0].QuerySelector(".pub-desk-contact-url")!.TextContent.Trim());
            Assert.Equal("Open", rows[0].QuerySelector(".pub-desk-contact-act")!.TextContent.Trim());
            Assert.Equal("Message", rows[1].QuerySelector(".pub-desk-contact-act")!.TextContent.Trim());
        });
    }

    // Board DeskPublicContactVerified (#10243): an Instagram the teacher confirmed through Instagram Login REPLACES the typed one — its @handle,
    // «Instagram · підтверджено» and the check — and the other networks stay as typed. The test above is the control: nothing confirmed, the typed row.
    [Fact]
    public void DeskFrame_AConfirmedInstagram_ReplacesTheTypedOne_WithItsHandleAndTheMark()
    {
        _client.Profile = RichProfile();
        Services.AddSingleton<FlowOS.Web.Messenger.IPractitionerInstagramClient>(new OneInstagram("maria.bondar"));
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/p/slug?tab=contact");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll(".pub-desk-contact");
            Assert.Equal(2, rows.Count);
            Assert.Equal("https://www.instagram.com/maria.bondar/", rows[0].GetAttribute("href"));
            Assert.Equal("Instagramconfirmed", rows[0].QuerySelector(".pub-desk-contact-net")!.TextContent.Trim());
            Assert.Equal("confirmed", rows[0].QuerySelector(".pub-desk-contact-confirmed-word")!.TextContent.Trim());
            var handle = rows[0].QuerySelector("[name=instagram-confirmed]")!;
            Assert.Equal("@maria.bondar", handle.TextContent.Trim());
            Assert.NotNull(handle.QuerySelector("svg"));
            Assert.Equal("Message", rows[1].QuerySelector(".pub-desk-contact-act")!.TextContent.Trim());
        });
    }

    private sealed class OneInstagram(string username) : FlowOS.Web.Messenger.IPractitionerInstagramClient
    {
        public Task<FlowOS.Modules.Messenger.Application.Queries.PractitionerInstagramView?> GetAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Modules.Messenger.Application.Queries.PractitionerInstagramView?>(new(username, DateTimeOffset.UnixEpoch));

        public Task<bool> DisconnectAsync(Guid actorId, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    [Fact]
    public void DeskFrame_TheFootPill_BooksTheFirstSession_AndIsAbsentWithoutOne()
    {
        _client.Profile = RichProfile();
        var first = SessionOn("Вечірня віньяса", new DateTimeOffset(2031, 3, 12, 17, 0, 0, TimeSpan.Zero));
        _schedule.Sessions.Add(first);

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.Equal($"/p/slug?book={first.SlotId}", cut.Find("a.pub-desk-book").GetAttribute("href")));
    }

    [Fact]
    public void DeskFrame_WithNoSessions_HasNoFootPill()
    {
        _client.Profile = RichProfile();

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-desk-tab")));
        Assert.Empty(cut.FindAll(".pub-desk-book"));
    }

    private static PublicPractitionerProfileDto MakeProfile(string slug, string disciplineName, string element) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Teacher Daria", slug,
            [new DisciplineDto(disciplineName, "Yoga", char.ToUpper(element[0]) + element[1..])], [], null);

    private sealed class FakePublicProfileClient : IPractitionerClient
    {

        // #5129 — the owner-editable public handle. Not exercised here; the body only calls SetSlugAsync
        // when the value actually changed, so an untouched slug never reaches this.
        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(true);
        public PublicPractitionerProfileDto? Profile { get; set; }

        // A test that needs the page's first render to come BEFORE the profile does sets this and releases it later.
        public TaskCompletionSource? Gate { get; set; }

        public async Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken ct)
        {
            if (Gate is not null)
                await Gate.Task;

            return Profile;
        }

        // D52-P10 — the viewer's own profile, for the preview of one that is not Active.
        public PractitionerProfileDto? OwnProfile { get; set; }
        public List<PractitionerProfileId> Activated { get; } = [];

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult(OwnProfile is { } own && own.ActorId == actorId.Value ? OwnProfile : null);
        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken ct)
        {
            Activated.Add(profileId);
            return Task.FromResult<PractitionerProfileDto>(null!);
        }
        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId actorId, string? bio, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> ReorderGalleryAsync(PlatformActorId actorId, IReadOnlyList<string> itemRefs, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
    }

    // #4858 — the share card, and the ORDER is what these two guard. A person sharing their profile
    // shares themselves; the platform card is what a missing photo falls back to, never what every
    // profile shows. One test alone cannot say that: assert only the fallback and a page that ignored
    // the avatar entirely would pass; assert only the avatar and a page with no fallback would.
    [Fact]
    public void OgImage_IsTheInstructorsLinkCard_AndItsNameFollowsTheFace()
    {
        var actorId = Guid.NewGuid();
        var profile = new PublicPractitionerProfileDto(
            Guid.NewGuid(), actorId, "Teacher", "slug",
            [new DisciplineDto("Vinyasa", "Yoga", "Wood")], [], null);
        _client.Profile = profile;
        _avatars.Faces[actorId] = "p.abc.def";

        // HeadContent renders outside the component's own tree — HeadOutlet must render alongside it
        // for cut.Find to see the emitted <meta> tags (same convention LandingPageTests uses).
        JSInterop.Mode = JSRuntimeMode.Loose;
        var cut = Render(builder =>
        {
            builder.OpenComponent<Microsoft.AspNetCore.Components.Web.HeadOutlet>(0);
            builder.CloseComponent();
            builder.OpenComponent<PractitionerPublicProfilePage>(1);
            builder.AddAttribute(2, nameof(PractitionerPublicProfilePage.Slug), "slug");
            builder.CloseComponent();
        });

        cut.WaitForAssertion(() =>
        {
            var ogImage = cut.Find("meta[property='og:image']").GetAttribute("content");
            // #7545: the card, named by the hash of what it shows — and the face is part of what it shows, so a person with a face has another card than one without.
            var withFace = SocialCardKey.Path(SocialCardKind.Instructor, "slug", SocialCardBuilders.Instructor(profile, "p.abc.def"));
            var withoutFace = SocialCardKey.Path(SocialCardKind.Instructor, "slug", SocialCardBuilders.Instructor(profile, null));
            Assert.EndsWith(withFace, ogImage);
            Assert.NotEqual(withFace, withoutFace);
            Assert.DoesNotContain(SocialImage.DefaultPath, ogImage);
            Assert.Equal(ogImage, cut.Find("meta[name='twitter:image']").GetAttribute("content"));
        });
    }

    [Fact]
    public void OgImage_IsTheInstructorsLinkCard_EvenWhenThePersonHasNoFace()
    {
        var profile = MakeProfile("slug", "Vinyasa", "wood");
        _client.Profile = profile;

        // HeadContent renders outside the component's own tree — HeadOutlet must render alongside it
        // for cut.Find to see the emitted <meta> tags (same convention LandingPageTests uses).
        JSInterop.Mode = JSRuntimeMode.Loose;
        var cut = Render(builder =>
        {
            builder.OpenComponent<Microsoft.AspNetCore.Components.Web.HeadOutlet>(0);
            builder.CloseComponent();
            builder.OpenComponent<PractitionerPublicProfilePage>(1);
            builder.AddAttribute(2, nameof(PractitionerPublicProfilePage.Slug), "slug");
            builder.CloseComponent();
        });

        cut.WaitForAssertion(() =>
        {
            var ogImage = cut.Find("meta[property='og:image']").GetAttribute("content");
            // No face: the card still draws (the initials stand in), and it is the instructor's card, never the platform default.
            Assert.EndsWith(SocialCardKey.Path(SocialCardKind.Instructor, "slug", SocialCardBuilders.Instructor(profile, null)), ogImage);
            Assert.DoesNotContain(SocialImage.DefaultPath, ogImage);
            Assert.Equal(ogImage, cut.Find("meta[name='twitter:image']").GetAttribute("content"));

            // An image is emitted in BOTH states, so the card type does not vary with the avatar.
            Assert.Equal("summary_large_image", cut.Find("meta[name='twitter:card']").GetAttribute("content"));
        });
    }

    private sealed class FakePersonAvatarClient : IPersonAvatarClient
    {
        public Dictionary<Guid, string> Faces { get; } = [];

        public Task<string?> GetAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult(Faces.GetValueOrDefault(actorId.Value));

        public Task<IReadOnlyDictionary<Guid, string>> GetManyAsync(
            IReadOnlyCollection<PlatformActorId> actorIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<Guid, string>>(
                actorIds.Where(a => Faces.ContainsKey(a.Value)).ToDictionary(a => a.Value, a => Faces[a.Value]));

        public Task<string?> SetAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken ct)
            => throw new NotSupportedException();

        public Task ClearAsync(PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
    }
}
