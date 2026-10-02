using FlowOS.Web.SEO;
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
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class PractitionerPublicProfileAuraTests : FlowOSTestContext
{
    private readonly FakePublicProfileClient _client = new();
    private readonly FakePersonAvatarClient _avatars = new();
    private readonly FakePublicScheduleClient _schedule = new();

    public PractitionerPublicProfileAuraTests()
    {
        Services.AddSingleton<IPractitionerClient>(_client);
        Services.AddSingleton<IPersonAvatarClient>(_avatars);
        Services.AddSingleton<IFollowClient>(new NullFollowClient());
        Services.AddSingleton<IPublicScheduleClient>(_schedule);
    }

    private sealed class NullFollowClient : IFollowClient
    {
        public Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingStudioAsync(PlatformActorId student, TenantId studio, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingStudioAsync(PlatformActorId student, TenantId studio, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> FollowsAnyoneAsync(PlatformActorId follower, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<IReadOnlyList<FlowOS.Web.Student.FollowerRowDto>> GetFollowersAsync(PlatformActorId owner, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<FlowOS.Web.Student.FollowerRowDto>>([]);
        public Task SetFollowerBlockedAsync(PlatformActorId owner, PlatformActorId follower, bool blocked, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Theory]
    [InlineData("wood")]
    [InlineData("fire")]
    [InlineData("earth")]
    [InlineData("metal")]
    [InlineData("water")]
    public void AuraRenders_WithExpectedElementClass(string element)
    {
        _client.Profile = MakeProfile("slug", element.Substring(0, 1).ToUpper() + element.Substring(1), element);

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
            Assert.NotEmpty(cut.FindAll($".pub-aura--{element}")));
    }

    [Fact]
    public void AuraAbsent_WhenNoDisciplines()
    {
        _client.Profile = new PublicPractitionerProfileDto(
            Guid.NewGuid(), Guid.NewGuid(), "Teacher", "slug", [], [], null);

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".pub-aura")));
    }

    [Fact]
    public void PracticeQualitiesBlock_NotRendered_OnPublicPage()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".pub-aura--wood"));
            Assert.Empty(cut.FindAll(".pq-row"));
        });
    }

    // #2189: the Follow toggle is auth-gated — an anonymous viewer (no AuthState) never sees it.
    [Fact]
    public void FollowButton_Absent_WhenAnonymous()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".pub-plate"));      // toolbar renders
            Assert.Empty(cut.FindAll(".pub-ak[aria-pressed]")); // but the Follow toggle does not
        });
    }

    // #2450 — the Share key must actually do something (native share / clipboard copy), not silently
    // no-op despite carrying the emphasized primary treatment.
    [Fact]
    public void ShareButton_InvokesTheShareModule_AndShowsCopiedFeedback()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        var shareModule = JSInterop.SetupModule($"./js/share.js?v={FlowOS.Web.AssetVersion.Current}");
        shareModule.Setup<string>("shareOrCopy", _ => true).SetResult("copied");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-ak-prim")));
        cut.Find(".pub-ak-prim").Click();

        cut.WaitForAssertion(() => Assert.Contains("Copied", cut.Find(".pub-ak-prim").TextContent));
    }

    // #2681 — the face on a practitioner's public page is the PERSON'S. The profile DTO no longer carries
    // an avatar, so this asserts what actually has to be true now: the page resolves the person behind the
    // profile (by its ActorId) and renders THAT photo.
    [Fact]
    public void ShowsAvatarImage_WhenThePersonBehindTheProfileHasAFace()
    {
        var actorId = Guid.NewGuid();
        _client.Profile = new PublicPractitionerProfileDto(
            Guid.NewGuid(), actorId, "Teacher", "slug",
            [new DisciplineDto("Vinyasa", "Yoga", "Wood")], [], null);
        _avatars.Faces[actorId] = "p.abc.def";

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            // #3947 — FlowAvatar clips the photo into the ring via an SVG <image href="/media/…">
            // (Size=140/CorePortion=0.85, matching the profile-hero canon), not a separate <img> overlay.
            var img = cut.Find("image");
            Assert.Equal("/media/p.abc.def", img.GetAttribute("href"));
        });
    }

    // The other half of the same rule: a person with no face falls back to the letter avatar, never a
    // broken <image>.
    [Fact]
    public void ShowsNoAvatarImage_WhenThePersonHasNoFace()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-av-wrap")));
        Assert.Empty(cut.FindAll("image"));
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
            Assert.NotEmpty(cut.FindAll(".pub-cta"));
            Assert.Equal($"/s/synteza/book/{soonest}", cut.Find(".pub-cta-key").GetAttribute("href"));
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

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-cta")));

        // #6745 — ".pub-session-when" is the row's lead fact, the same d MMM, HH:mm string the CTA names.
        var when = cut.Find(".pub-session-when").TextContent.Trim();
        Assert.NotEmpty(when);
        Assert.Contains(when, cut.Find(".pub-cta-key").TextContent);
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
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-session-row")));
        return cut;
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
    public void Sessions_HeadingBadgeDoesNotChangeWhenShowMoreRevealsADifferingRow()
    {
        for (var i = 1; i <= 5; i++)
        {
            AddSession("synteza", FreeTrial, i);
        }

        AddSession("prostir", null, 6);

        var cut = RenderSessions();

        Assert.Empty(cut.FindAll(".pub-sessions-trial"));
        Assert.Equal(5, cut.FindAll(".pub-session-trial").Count);

        cut.Find(".pub-sessions-more").Click();

        Assert.Empty(cut.FindAll(".pub-sessions-trial"));
        Assert.Equal(5, cut.FindAll(".pub-session-trial").Count);
    }

    // #6756 — when sits above how much in the right column; title and studio are separate lines on the left.
    [Fact]
    public void SessionRow_StacksTimeOverPriceOnTheRight_AndTitleOverStudioOnTheLeft()
    {
        AddSession("synteza", null, 1);
        AddSession(null, null, 2, priceKopecks: null);

        var cut = RenderSessions();

        var rows = cut.FindAll(".pub-session-row");
        Assert.All(rows, r =>
        {
            var side = r.QuerySelector(".pub-session-side")!.Children;
            Assert.Equal(2, side.Length);
            Assert.Contains("pub-session-when", side[0].ClassName);
            Assert.Contains("pub-session-price", side[1].ClassName);

            var info = r.QuerySelector(".pub-session-info")!.Children;
            Assert.Contains("pub-session-title", info[0].ClassName);
            Assert.Contains("pub-session-studio", info[1].ClassName);
            Assert.DoesNotContain("·", info[0].TextContent);
        });
        Assert.Contains("Hatha", cut.Find(".pub-session-title").TextContent);
    }

    [Fact]
    public void StickyCta_Absent_WhenNoSessions()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-shell")));
        Assert.Empty(cut.FindAll(".pub-cta"));
    }

    // #5496 — a busy practitioner's Sessions region stops at 5 rows on first render (measured on
    // staging: 10 rows already ran 804px against a 900px viewport) and offers "show more" instead.
    [Fact]
    public void SessionsList_CapsAtFiveRows_AndShowsTheMoreKey()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        for (var i = 0; i < 8; i++)
        {
            _schedule.Sessions.Add(new PublicPractitionerSessionDto(
                Guid.NewGuid(), "synteza", "Синтез", $"Class {i}",
                DateTimeOffset.UtcNow.AddDays(i + 1), DateTimeOffset.UtcNow.AddDays(i + 1).AddHours(1)));
        }

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(5, cut.FindAll(".pub-session-row").Count);
            Assert.NotEmpty(cut.FindAll(".pub-sessions-more"));
        });
    }

    // The other half: clicking "show more" reveals the rest of the already-fetched list, with no
    // second query — FakePublicScheduleClient.GetUpcomingClassesByInstructorAsync is not re-invoked
    // by this test, only the render is re-asserted after the click.
    [Fact]
    public void SessionsList_ShowMore_RevealsTheRest()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        for (var i = 0; i < 8; i++)
        {
            _schedule.Sessions.Add(new PublicPractitionerSessionDto(
                Guid.NewGuid(), "synteza", "Синтез", $"Class {i}",
                DateTimeOffset.UtcNow.AddDays(i + 1), DateTimeOffset.UtcNow.AddDays(i + 1).AddHours(1)));
        }

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-sessions-more")));

        cut.Find(".pub-sessions-more").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(8, cut.FindAll(".pub-session-row").Count);
            Assert.Empty(cut.FindAll(".pub-sessions-more"));
        });
    }

    // The cap bounds the LIST, not the CTA: the sticky CTA must still book the true soonest session
    // even when it sits outside the 5 visible rows (it never does today, since it's always the first
    // row — this guards against VisibleSessions ever leaking into NextSession by accident).
    [Fact]
    public void StickyCta_StillBooksTheSoonestSession_WhenSessionsListIsCapped()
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
            Assert.Equal($"/s/synteza/book/{soonest}", cut.Find(".pub-cta-key").GetAttribute("href")));
    }

    private sealed class FakePublicScheduleClient : IPublicScheduleClient
    {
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

    // #6835, canon §3b — the markup contract the overflow script measures. Follow and Share are PINNED
    // (never fold) and keep their name when the script hides their caption; social keys are the
    // hideable run; the toggle is in the DOM but `hidden` until the script finds keys that do not fit.
    [Fact]
    public void ThePlate_IsAKeyRow_PinnedActionsKeepTheirName_AndTheToggleStartsHidden()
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
            var plate = cut.Find(".pub-plate");
            Assert.True(plate.HasAttribute("data-key-row"));

            var share = plate.QuerySelector(".pub-ak-prim")!;
            Assert.True(share.HasAttribute("data-key-pinned"));
            Assert.False(string.IsNullOrWhiteSpace(share.GetAttribute("aria-label")));
            Assert.Equal(share.GetAttribute("aria-label"), share.QuerySelector(".fkr-cap")!.TextContent.Trim());

            var socials = plate.QuerySelectorAll(".pub-ak-social");
            Assert.Equal(2, socials.Length);
            Assert.All(socials, k =>
            {
                Assert.True(k.HasAttribute("data-key"));
                Assert.False(k.HasAttribute("data-key-pinned"));
                Assert.NotNull(k.QuerySelector(".fkr-cap"));
            });

            var toggle = plate.QuerySelector("[data-key-toggle]")!;
            Assert.True(toggle.HasAttribute("hidden"));
            Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
            Assert.Equal("pub-plate-keys", toggle.GetAttribute("aria-controls"));
            Assert.Equal("pub-plate-keys", plate.Id);
            Assert.Contains("{0}", toggle.GetAttribute("data-label-more"));
        });
    }

    // The control for the assertion above: the same page, the same render path, nothing configured — so
    // "renders two keys" cannot be an artefact of the keys rendering unconditionally. The positive half
    // is in the same read: Share must still be there, or an empty result would pass for a plate that
    // failed to render at all.
    [Fact]
    public void SocialKeys_AbsentEntirely_WhenNoNetworkIsSet()
    {
        _client.Profile = MakeProfile("slug", "Hatha", "earth");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".pub-plate .pub-ak-prim"));
            Assert.Empty(cut.FindAll(".pub-ak-social"));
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

    // The keys sit beside Share, and Share stays the emphasized one — the ruling put them next to it,
    // not in place of it.
    [Fact]
    public void SocialKeys_SitBesideShare_WhichStaysEmphasized()
    {
        _client.Profile = MakeProfile("slug", "Hatha", "earth") with
        {
            SocialLinks = [new SocialLinkDto("Instagram", "https://instagram.com/daria")]
        };

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            var keys = cut.FindAll(".pub-plate > *").Select(e => e.ClassName ?? string.Empty).ToList();
            var social = keys.FindIndex(c => c.Contains("pub-ak-social"));
            var prim = keys.FindIndex(c => c.Contains("pub-ak-prim"));
            Assert.True(social >= 0 && prim >= 0);
            Assert.True(social < prim, "the social keys precede the emphasized Share key");
        });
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

        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken ct)
            => Task.FromResult(Profile);

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto?>(null);
        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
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
        public Task<PractitionerProfileDto> SetDefaultGalleryItemAsync(PlatformActorId actorId, string? itemRef, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<PracticeQualitiesDto?>(null);
    }

    // #4858 — the share card, and the ORDER is what these two guard. A person sharing their profile
    // shares themselves; the platform card is what a missing photo falls back to, never what every
    // profile shows. One test alone cannot say that: assert only the fallback and a page that ignored
    // the avatar entirely would pass; assert only the avatar and a page with no fallback would.
    [Fact]
    public void OgImage_IsThePractitionersOwnFace_WhenThereIsOne()
    {
        var actorId = Guid.NewGuid();
        _client.Profile = new PublicPractitionerProfileDto(
            Guid.NewGuid(), actorId, "Teacher", "slug",
            [new DisciplineDto("Vinyasa", "Yoga", "Wood")], [], null);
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
            Assert.EndsWith("/media/p.abc.def", ogImage);
            Assert.DoesNotContain(SocialImage.DefaultPath, ogImage);
            Assert.Equal(ogImage, cut.Find("meta[name='twitter:image']").GetAttribute("content"));
        });
    }

    [Fact]
    public void OgImage_FallsBackToThePlatformCard_WhenThePersonHasNoFace()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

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
            Assert.EndsWith(SocialImage.DefaultPath, ogImage);
            Assert.Equal(ogImage, cut.Find("meta[name='twitter:image']").GetAttribute("content"));

            // An image is now emitted in BOTH states, so the card type no longer varies with the avatar.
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

        public Task<string> SetAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken ct)
            => throw new NotSupportedException();

        public Task ClearAsync(PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
    }
}
