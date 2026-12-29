// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Account;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Seeding;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #5323 — split out of SecuritySettingsBodyTests: display name and social media link moved to
// PersonalInfoSettingsBody. Test doubles duplicated rather than shared, matching this project's existing
// per-file convention (see SecuritySettingsBodyTests/FeedPage*Tests, which duplicate the same fakes).
public sealed class PersonalInfoSettingsBodyTests : FlowOSTestContext
{
    [Fact]
    public void ChangingDisplayName_CommitsInline_ThroughPractitionerClient_NoPageNavigation()
    {
        var spyPractitioner = new SpyPractitionerClient();
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spyPractitioner);

        var told = 0;
        Services.GetRequiredService<FlowOS.Web.Shell.ShellAccountSignal>().Changed += () => told++;

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='DisplayName']")));

        cut.Find("input[name='DisplayName']").Change("New Name");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("New Name", spyPractitioner.LastDisplayName);
            Assert.Equal(1, told); // #13722 — the rail is told
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    // #13146 (D52-X105): the student's checklist asks for «Ім'я та прізвище», so the field it sends the person to is called the same.
    [Fact]
    public void TheNameField_IsCalledWhatTheProfileChecklistItemAsksFor()
    {
        var culture = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("uk");
        try
        {
            WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: new SpyPractitionerClient());
            var asked = Services.GetRequiredService<IStringLocalizer<FlowOS.Web.Localization.SharedResource>>()["ProfileChecklist.Item.FullName"].Value;

            var cut = Render<PersonalInfoSettingsBody>();

            cut.WaitForAssertion(() => Assert.Contains(asked.Replace('\'', '’'), System.Net.WebUtility.HtmlDecode(cut.Markup), StringComparison.Ordinal));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = culture;
        }
    }

    // #5793 — the row must revert to the last-saved name when the domain refuses the write, not keep
    // showing the refused input until reload: _displayName used to be assigned before validation ran.
    [Fact]
    public void RefusedDisplayName_RevertsTheInput_ToTheStoredValue()
    {
        var spyPractitioner = new SpyPractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Stored Name", "slug", "Active", [], [], null, null, DateTimeOffset.UtcNow),
            RejectDisplayNameWith = FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Practitioner.DisplayNameLooksLikeEmail,
        };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spyPractitioner);

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.Equal("Stored Name", cut.Find("input[name='DisplayName']").GetAttribute("value")));

        cut.Find("input[name='DisplayName']").Change("probe@example.com");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("flow-inline-message-error", cut.Markup);
            Assert.Equal("Stored Name", cut.Find("input[name='DisplayName']").GetAttribute("value"));
        });
        Assert.Null(spyPractitioner.LastDisplayName);
    }

    [Fact]
    public void BlankDisplayName_ShowsInlineError_NeverCallsTheClient()
    {
        var spyPractitioner = new SpyPractitionerClient();
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spyPractitioner);

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='DisplayName']")));

        cut.Find("input[name='DisplayName']").Change("   ");

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Null(spyPractitioner.LastDisplayName);
    }

    [Fact]
    public void SocialMediaLinkRow_IsAbsent_WhenTheHostPageDoesNotAskForIt()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"));

        var cut = Render<PersonalInfoSettingsBody>();

        // The control that proves the gate holds is the input; assert the peer row rendered too, so a
        // body that failed to render at all cannot pass this test by being empty.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='DisplayName']")));
        Assert.Empty(cut.FindAll("input[name='SocialMediaLink']"));
    }

    // #7145 — the practitioner block's per-network keys already cover the person's links, so the single-link field is
    // not rendered a second time for someone who has both; the keys' presence is the positive half of the assertion.
    [Fact]
    public void SocialMediaLinkRow_IsHidden_WhenThePractitionerBlockShows()
    {
        var spy = new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria") };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spy);

        var cut = Render<PersonalInfoSettingsBody>(ps => ps.Add(p => p.ShowSocialMediaLink, true));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pinf-socials .sl")));
        Assert.Empty(cut.FindAll("input[name='SocialMediaLink']"));
    }

    [Fact]
    public void SocialMediaLinkRow_RendersTheStoredValue_WhenTheHostPageAsksForIt()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        user.SetSocialMediaLink(SocialMediaLink.Create("https://instagram.com/someone"));
        WireUp(user, identityClient: new SpyPersonalInfoIdentityClient(user));

        var cut = Render<PersonalInfoSettingsBody>(ps => ps.Add(p => p.ShowSocialMediaLink, true));

        cut.WaitForAssertion(() => Assert.Equal(
            "https://instagram.com/someone",
            cut.Find("input[name='SocialMediaLink']").GetAttribute("value")));
    }

    [Fact]
    public void ChangingSocialMediaLink_CommitsInline_ThroughTheScopeIsolatedClient()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        WireUp(user, identityClient: new SpyPersonalInfoIdentityClient(user));

        var cut = Render<PersonalInfoSettingsBody>(ps => ps.Add(p => p.ShowSocialMediaLink, true));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='SocialMediaLink']")));

        cut.Find("input[name='SocialMediaLink']").Change("https://instagram.com/someone");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("https://instagram.com/someone", user.SocialMediaLink?.Value);
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    // #4789 — additive-only: a blank value CLEARS the link instead of being rejected the way the required
    // Display name row rejects it. The two rows sit next to each other, so the difference has to be
    // asserted, not assumed from the field being optional.
    [Fact]
    public void BlankSocialMediaLink_ClearsIt_AndReportsSuccess()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        user.SetSocialMediaLink(SocialMediaLink.Create("https://instagram.com/someone"));
        WireUp(user, identityClient: new SpyPersonalInfoIdentityClient(user));

        var cut = Render<PersonalInfoSettingsBody>(ps => ps.Add(p => p.ShowSocialMediaLink, true));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='SocialMediaLink']")));

        cut.Find("input[name='SocialMediaLink']").Change("   ");

        cut.WaitForAssertion(() =>
        {
            Assert.Null(user.SocialMediaLink);
            Assert.Contains("flow-inline-message-success", cut.Markup);
            Assert.DoesNotContain("flow-inline-message-error", cut.Markup);
        });
    }

    [Fact]
    public void MalformedSocialMediaLink_ShowsInlineError_AndLeavesTheStoredValueUntouched()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        user.SetSocialMediaLink(SocialMediaLink.Create("https://instagram.com/someone"));
        WireUp(user, identityClient: new SpyPersonalInfoIdentityClient(user));

        var cut = Render<PersonalInfoSettingsBody>(ps => ps.Add(p => p.ShowSocialMediaLink, true));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='SocialMediaLink']")));

        cut.Find("input[name='SocialMediaLink']").Change("not a url");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("https://instagram.com/someone", user.SocialMediaLink?.Value);
            Assert.Contains("flow-inline-message-error", cut.Markup);
        });
    }

    // #5602 — the city row: instant-apply, pre-filled from whichever facet's profile carries a Location,
    // written to that facet's client on commit.
    [Fact]
    public void CityRow_RendersThePractitionerProfilesStoredLocation()
    {
        var spyPractitioner = new SpyPractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Someone", "slug", "Active", [], [], "Kyiv", null, DateTimeOffset.UtcNow),
        };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spyPractitioner);

        var cut = Render<PersonalInfoSettingsBody>();

        cut.WaitForAssertion(() => Assert.Equal("Kyiv", cut.Find("input[name='Location']").GetAttribute("value")));
    }

    [Fact]
    public void ChangingCity_CommitsInline_ThroughPractitionerClient()
    {
        var spyPractitioner = new SpyPractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Someone", "slug", "Active", [], [], null, null, DateTimeOffset.UtcNow),
        };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spyPractitioner);

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='Location']")));

        cut.Find("input[name='Location']").Change("Львів");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Львів", spyPractitioner.LastLocation);
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    // #12375 — a space's request for a teacher is matched by the city's catalogue name, so a known city is stored under it; an unknown one is kept as typed (the control).
    [Theory]
    [InlineData("м. київ", "Київ")]
    [InlineData("Kyiv, Україна", "Київ")]
    [InlineData("Старе Село", "Старе Село")]
    [InlineData("Київ, Бориспільський район", "Київ, Бориспільський район")]
    public void ChangingCity_StoresTheCatalogueName_WhenTheCatalogueKnowsIt(string typed, string stored)
    {
        var spyPractitioner = new SpyPractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Someone", "slug", "Active", [], [], null, null, DateTimeOffset.UnixEpoch),
        };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spyPractitioner);
        Services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference>(FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCityReference.FromJson(
            """{ "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [ "Kyiv" ] } ] }"""));

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='Location']")));

        cut.Find("input[name='Location']").Change(typed);

        cut.WaitForAssertion(() => Assert.Equal(stored, spyPractitioner.LastLocation));
    }

    // Neither facet exists (NullPractitionerClient/NullStudentClient both answer no profile): the row
    // still renders — same posture as the display-name row — but a commit reports the same "no profile
    // yet" degrade, not a silent no-op and not a write to nothing.
    [Fact]
    public void ChangingCity_WithNeitherFacet_ShowsNoProfileMessage_NeverCallsAClient()
    {
        var spyPractitioner = new SpyPractitionerClient();
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spyPractitioner);

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='Location']")));

        cut.Find("input[name='Location']").Change("Львів");

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Null(spyPractitioner.LastLocation);
    }

    // The student-only branch of OnLocationChangedAsync — every city test above exercises the
    // practitioner facet only, and WireUp's studentClient parameter existed unused for it (caught in
    // review on PR #5685).
    [Fact]
    public void ChangingCity_WithOnlyAStudentFacet_CommitsThroughStudentClient_NeverTouchesPractitioner()
    {
        var spyPractitioner = new SpyPractitionerClient();
        var spyStudent = new SpyStudentClient
        {
            Profile = new StudentProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Someone", "Active", [], false, "Kyiv", DateTimeOffset.UtcNow),
        };
        WireUp(
            FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"),
            practitionerClient: spyPractitioner,
            studentClient: spyStudent);

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.Equal("Kyiv", cut.Find("input[name='Location']").GetAttribute("value")));

        cut.Find("input[name='Location']").Change("Львів");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Львів", spyStudent.LastLocation);
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
        Assert.Null(spyPractitioner.LastLocation);
    }

    // The spec's explicit rule (PersonalInfoSettingsBody/spec.md — City #5602) is "written to EVERY
    // facet the actor holds", unlike the display-name row's exception-based degrade. A dual-facet actor
    // is the only case that can tell "wrote to one" apart from "wrote to every".
    [Fact]
    public void ChangingCity_WithBothFacets_CommitsThroughBothClients()
    {
        var spyPractitioner = new SpyPractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Someone", "slug", "Active", [], [], "Kyiv", null, DateTimeOffset.UtcNow),
        };
        var spyStudent = new SpyStudentClient
        {
            Profile = new StudentProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Someone", "Active", [], false, "Kyiv", DateTimeOffset.UtcNow),
        };
        WireUp(
            FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"),
            practitionerClient: spyPractitioner,
            studentClient: spyStudent);

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.Equal("Kyiv", cut.Find("input[name='Location']").GetAttribute("value")));

        cut.Find("input[name='Location']").Change("Львів");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Львів", spyPractitioner.LastLocation);
            Assert.Equal("Львів", spyStudent.LastLocation);
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    // A blank commit is a no-op — neither of the two editors this row replaced offered a way to clear
    // the city either, and the domain write path takes a non-nullable string.
    [Fact]
    public void BlankCity_IsANoOp_NeverCallsTheClient()
    {
        var spyPractitioner = new SpyPractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Someone", "slug", "Active", [], [], "Kyiv", null, DateTimeOffset.UtcNow),
        };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spyPractitioner);

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.Equal("Kyiv", cut.Find("input[name='Location']").GetAttribute("value")));

        cut.Find("input[name='Location']").Change("   ");

        Assert.Null(spyPractitioner.LastLocation);
    }

    // #6958 — the practitioner profile block. Presence-gated on a practitioner profile existing, so a
    // pure student (NullPractitionerClient answers no profile) must not see its first field.
    [Fact]
    public void PractitionerBlock_IsAbsent_ForAPureStudent()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"));

        var cut = Render<PersonalInfoSettingsBody>();

        // The always-field proves the body rendered, so absence of the practitioner block is the gate, not a blank body.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='DisplayName']")));
        Assert.Empty(cut.FindAll("[data-testid='profile-url']"));
        Assert.Empty(cut.FindAll("textarea[name='practitioner-bio']"));
        Assert.Empty(cut.FindAll("a.pinf-url-open"));
        Assert.Empty(cut.FindAll(".pinf-socials"));
    }

    // #7141 — the length limit is the bio's placeholder, not a paragraph. #7145 — no divider anywhere, and the
    // practice-since editor is gone from the UI.
    [Fact]
    public void PractitionerBlock_HasNoDivider_NoPracticeSinceField_LimitIsThePlaceholder_AndNoHintParagraphsRemain()
    {
        var spy = new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria", bio: null, practiceSince: 2015) };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spy);

        var cut = Render<PersonalInfoSettingsBody>();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("hr"));
            Assert.Empty(cut.FindAll("input[name='practitioner-practice-since']"));
            var placeholder = cut.Find("textarea[name='practitioner-bio']").GetAttribute("placeholder");
            Assert.Contains(PractitionerBio.MaxLength.ToString(), placeholder);
            Assert.Empty(cut.FindAll("p.pinf-hint"));
        });
    }

    // #7145 — order below the identity block is bio, socials, profile link; the link opens the public page in a new tab.
    [Fact]
    public void PractitionerBlock_OrdersBioSocialsProfileLink_AndOpenKeyTargetsThePublicPage()
    {
        var spy = new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria") };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spy);

        var cut = Render<PersonalInfoSettingsBody>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.pinf-url-open")));
        var markup = cut.Markup;
        Assert.True(markup.IndexOf("practitioner-bio", StringComparison.Ordinal) < markup.IndexOf("pinf-socials", StringComparison.Ordinal));
        Assert.True(markup.IndexOf("pinf-socials", StringComparison.Ordinal) < markup.IndexOf("profile-url", StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".pinf-top .pinf-socials"));

        var open = cut.Find("a.pinf-url-open");
        Assert.EndsWith("/p/maria", open.GetAttribute("href"));
        Assert.Equal("_blank", open.GetAttribute("target"));
        Assert.Contains("noopener", open.GetAttribute("rel"));
    }

    // #7293 — the link used to be built from the request origin, so a host reached through a container's own
    // name (host.containers.internal:5000 on a dev machine) showed that name in a link the person copies and sends.
    [Fact]
    public void ProfileLink_IsBuiltFromTheConfiguredPublicOrigin_NotTheRequestHost()
    {
        Services.AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(
            new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Seo:BaseUrl"] = "https://flowos.in.ua" })
                .Build());
        var spy = new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria") };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spy);

        var cut = Render<PersonalInfoSettingsBody>();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("https://flowos.in.ua/p/maria", cut.Find("[data-testid='profile-url']").TextContent.Trim());
            Assert.Equal("https://flowos.in.ua/p/maria", cut.Find("a.pinf-url-open").GetAttribute("href"));
        });
    }

    [Fact]
    public void PractitionerBlock_RendersStoredFields_WhenAProfileExists()
    {
        var spy = new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria", bio: "Про мене", practiceSince: 2015, instagram: "https://instagram.com/maria") };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spy);

        var cut = Render<PersonalInfoSettingsBody>();

        cut.WaitForAssertion(() =>
        {
            Assert.EndsWith("/p/maria", cut.Find("[data-testid='profile-url']").TextContent);
            Assert.Equal("Про мене", cut.Find("textarea[name='practitioner-bio']").TextContent);
            Assert.Single(cut.FindAll(".sl-key--set"));
        });

        cut.Find(".sl-key--set").Click();
        Assert.Equal("https://instagram.com/maria", cut.Find($"input[name='{FirstSocialInputName}']").GetAttribute("value"));
    }

    [Fact]
    public void ChangingBio_CommitsInline_ThroughPractitionerClient()
    {
        var spy = new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria") };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spy);

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("textarea[name='practitioner-bio']")));

        cut.Find("textarea[name='practitioner-bio']").Change("Нова біографія");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Нова біографія", spy.LastBio);
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    // Blank bio clears (null reaches the client), not rejected.
    [Fact]
    public void BlankBio_ClearsIt_ThroughPractitionerClient()
    {
        var spy = new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria", bio: "Старе") };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spy);

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("textarea[name='practitioner-bio']")));

        cut.Find("textarea[name='practitioner-bio']").Change("   ");

        cut.WaitForAssertion(() =>
        {
            Assert.True(spy.BioWasSet);
            Assert.Null(spy.LastBio);
        });
    }

    [Fact]
    public void ChangingSocialLink_CommitsTheMergedSet_ThroughPractitionerClient()
    {
        var firstNetwork = Enum.GetValues<SocialNetwork>()[0];
        var spy = new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria") };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spy);

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sl-key")));
        cut.FindAll(".sl-key")[0].Click();

        cut.Find($"input[name='{FirstSocialInputName}']").Change("maria");

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(spy.LastSocialLinks);
            Assert.Equal("https://instagram.com/maria", spy.LastSocialLinks![firstNetwork]);
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    [Fact]
    public void MalformedSocialLink_ShowsPerRowError_NeverWrites()
    {
        var spy = new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria") };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spy);

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sl-key")));
        cut.FindAll(".sl-key")[0].Click();

        cut.Find($"input[name='{FirstSocialInputName}']").Change("not a url");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sl-err")));
        Assert.Null(spy.LastSocialLinks);
    }

    // #7051 replaces the old hold-the-batch rule (#6958): SocialLinks raises a change only for a value that already
    // passed validation, so an invalid row never reaches the merged set and cannot make the domain refuse a valid
    // edit on another network — the valid edit commits at once, and the invalid text is simply not in the write.
    [Fact]
    public void ValidSocialEdit_WhileAnotherRowIsInvalid_CommitsAtOnce_WithoutTheInvalidValue()
    {
        var nets = Enum.GetValues<SocialNetwork>();
        var first = $"practitioner-social-{nets[0].ToString().ToLowerInvariant()}";
        var second = $"practitioner-social-{nets[1].ToString().ToLowerInvariant()}";
        var spy = new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria") };
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), practitionerClient: spy);

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sl-key")));

        cut.FindAll(".sl-key")[0].Click();
        cut.Find($"input[name='{first}']").Change("not a url");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sl-err")));
        Assert.Null(spy.LastSocialLinks);

        cut.FindAll(".sl-key")[1].Click();
        cut.Find($"input[name='{second}']").Change("maria");

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(spy.LastSocialLinks);
            Assert.Equal("https://t.me/maria", spy.LastSocialLinks![nets[1]]);
            Assert.Null(spy.LastSocialLinks![nets[0]]);
        });
    }

    private static string FirstSocialInputName =>
        $"practitioner-social-{Enum.GetValues<SocialNetwork>()[0].ToString().ToLowerInvariant()}";

    private static PractitionerProfileDto PractitionerWith(
        string slug, string? bio = null, int? practiceSince = null, string? instagram = null)
    {
        IReadOnlyList<SocialLinkDto>? links = instagram is null
            ? null
            : [new SocialLinkDto(Enum.GetValues<SocialNetwork>()[0].ToString(), instagram)];
        return new PractitionerProfileDto(
            Guid.NewGuid(), Guid.NewGuid(), "Someone", slug, "Active", [], [], null, bio, DateTimeOffset.UtcNow,
            PracticeSinceYear: practiceSince, SocialLinks: links);
    }

    // D52-P7 (#9865) — the avatar is ONE row «Аватар · превью ›» that opens a sheet; person-level, so it renders for every role.
    [Fact]
    public void AvatarRow_ShowsTheStoredPhoto_ForAPureStudent_AndOnlyTheSheetOffersRemove()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        WireUp(user);
        Services.AddSingleton<FlowOS.Web.Profile.IPersonAvatarClient>(
            new FakePersonAvatarClient(new Dictionary<Guid, string> { [user.Id] = "ref-123" }));

        var cut = Render<PersonalInfoSettingsBody>();

        cut.WaitForAssertion(() => Assert.Equal("/media/ref-123", cut.Find(".pinf-avatar-row .pinf-avatar-img").GetAttribute("src")));
        Assert.Empty(cut.FindAll(".pinf-avatar-remove"));
        Assert.Empty(cut.FindAll(".fsh-sheet"));

        cut.Find("button[name='avatar-open']").Click();

        Assert.Single(cut.FindAll(".fsh-sheet .pinf-avatar-remove"));
        Assert.Contains("Change photo", cut.Find(".pinf-avatar-row").TextContent);
    }

    [Fact]
    public void AvatarRow_WithNoPhoto_ShowsTheInitial_AndTheSheetHasNoRemoveKey()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"),
            practitionerClient: new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria") });

        var cut = Render<PersonalInfoSettingsBody>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pinf-avatar-row .pinf-avatar-initial")));
        Assert.Empty(cut.FindAll(".pinf-avatar-img"));
        Assert.Contains("Add photo", cut.Find(".pinf-avatar-row").TextContent);

        cut.Find("button[name='avatar-open']").Click();

        Assert.Single(cut.FindAll(".fsh-sheet .pinf-sheet-main .pinf-avatar-initial"));
        Assert.Empty(cut.FindAll(".pinf-avatar-remove"));
        Assert.Contains("JPEG, PNG, WebP", cut.Find(".fsh-sheet").TextContent);
    }

    [Fact]
    public void RemovingTheAvatar_CallsTheClient_AndFallsBackToTheInitial()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        WireUp(user);
        var avatar = new FakePersonAvatarClient(new Dictionary<Guid, string> { [user.Id] = "ref-123" });
        Services.AddSingleton<FlowOS.Web.Profile.IPersonAvatarClient>(avatar);

        var told = 0;
        Services.GetRequiredService<FlowOS.Web.Shell.ShellAccountSignal>().Changed += () => told++;

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[name='avatar-open']")));
        cut.Find("button[name='avatar-open']").Click();

        cut.Find(".pinf-avatar-remove").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, avatar.ClearCalls);
            Assert.Equal(1, told); // #13722 — the rail is told
            Assert.Empty(cut.FindAll(".pinf-avatar-img"));
            Assert.Empty(cut.FindAll("[role=alert]"));   // the new preview is the confirmation, no «Збережено» banner
        });
    }

    // «Готово» saves at once and there is no «Зберегти»: the sheet's only key closes it, and the page behind it is untouched.
    [Fact]
    public void AvatarSheet_ClosesWithItsScrim_AndTakesTheDockOverWhileOpen()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"));
        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[name='avatar-open']")));
        cut.Find("button[name='avatar-open']").Click();

        Assert.NotEmpty(cut.FindAll(".fsh-sheet"));
        Assert.Contains(dock.Current!.Keys!, k => k.Label == "Done");

        cut.Find(".fsh-scrim").Click();

        Assert.Empty(cut.FindAll(".fsh-sheet"));
    }

    // Every refusal the old hero upload learned (#2492/#2933/#3033) still holds where the avatar is edited now: an oversized
    // or undecodable crop is said out loud, a domain rejection is shown in the person's words, and anything else is contained.
    [Fact]
    public void OversizedCrop_ShowsAWarningInTheSheet_AndStoresNothing()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        WireUp(user);
        var avatars = new RecordingAvatarClient();
        Services.AddSingleton<FlowOS.Web.Profile.IPersonAvatarClient>(avatars);
        StubCrop(Convert.ToBase64String(new byte[11 * 1024 * 1024]));

        var cut = Render<PersonalInfoSettingsBody>();
        PickAndConfirm(cut);

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Find(".fsh-sheet [role=alert]").ClassName));
        Assert.Equal(0, avatars.SetCalls);
    }

    [Fact]
    public void UndecodableImage_ShowsAWarningInTheSheet_NotASilentClose()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        WireUp(user);
        var avatars = new RecordingAvatarClient();
        Services.AddSingleton<FlowOS.Web.Profile.IPersonAvatarClient>(avatars);
        StubCrop("error");

        var cut = Render<PersonalInfoSettingsBody>();
        PickAndConfirm(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsh-sheet [role=alert]")));
        Assert.Equal(0, avatars.SetCalls);
    }

    [Fact]
    public void DomainRejection_IsShownInTheSheet_InsteadOfASwallowedException()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        WireUp(user);
        Services.AddSingleton<FlowOS.Web.Profile.IPersonAvatarClient>(
            new RecordingAvatarClient { NextSetThrows = new InvalidOperationException("media.invalid_content_type") });
        StubCrop(CroppedBase64);

        var cut = Render<PersonalInfoSettingsBody>();
        PickAndConfirm(cut);

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Find(".fsh-sheet [role=alert]").ClassName));
    }

    [Fact]
    public void UnexpectedException_IsCaught_AndShownAsAnError_NotUncaught()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        WireUp(user);
        Services.AddSingleton<FlowOS.Web.Profile.IPersonAvatarClient>(
            new RecordingAvatarClient { NextSetThrows = new TimeoutException("simulated infra failure") });
        StubCrop(CroppedBase64);

        var cut = Render<PersonalInfoSettingsBody>();
        PickAndConfirm(cut);

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Find(".fsh-sheet [role=alert]").ClassName));
    }

    // The assertion the crop exists for: what reached the store is the framed area, not the file the person picked.
    [Fact]
    public void CroppedUpload_StoresTheCropAndNotTheOriginal_AndShowsTheNewPhoto()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        WireUp(user);
        var avatars = new RecordingAvatarClient();
        Services.AddSingleton<FlowOS.Web.Profile.IPersonAvatarClient>(avatars);
        StubCrop(CroppedBase64);

        var cut = Render<PersonalInfoSettingsBody>();
        PickAndConfirm(cut);

        cut.WaitForAssertion(() => Assert.Equal(1, avatars.SetCalls));
        Assert.Equal("cropped", avatars.LastBytesAsText);
        cut.WaitForAssertion(() => Assert.Equal("/media/p.actor.image", cut.Find(".fsh-sheet .pinf-avatar-img").GetAttribute("src")));
    }

    // Cancelling the frame leaves exactly the state that existed before the pick — nothing stored, nothing said.
    [Fact]
    public void CancellingTheCrop_StoresNothing()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        WireUp(user);
        var avatars = new RecordingAvatarClient();
        Services.AddSingleton<FlowOS.Web.Profile.IPersonAvatarClient>(avatars);
        StubCrop(CroppedBase64);

        var cut = Render<PersonalInfoSettingsBody>();
        Pick(cut);

        cut.Find(".fu-crop-cancel").Click();

        Assert.Equal(0, avatars.SetCalls);
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    private const string CroppedBase64 = "Y3JvcHBlZA==";

    private void StubCrop(string result)
    {
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        JSInterop.Setup<string>("flowosCrop.apply", _ => true).SetResult(result);
    }

    private void Pick(IRenderedComponent<PersonalInfoSettingsBody> cut)
    {
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[name='avatar-open']")));
        cut.Find("button[name='avatar-open']").Click();
        cut.FindComponent<Microsoft.AspNetCore.Components.Forms.InputFile>().UploadFiles(
            InputFileContent.CreateFromText("the original picked bytes", "photo.jpg", contentType: "image/jpeg"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fu-crop-acts")));
    }

    private void PickAndConfirm(IRenderedComponent<PersonalInfoSettingsBody> cut)
    {
        Pick(cut);
        cut.Find(".fu-crop-acts .fu-trigger").Click();
    }

    private sealed class RecordingAvatarClient : FlowOS.Web.Profile.IPersonAvatarClient
    {
        private string? _face;
        public int SetCalls { get; private set; }
        public Exception? NextSetThrows { get; set; }
        public string? LastBytesAsText { get; private set; }

        public Task<string?> SetAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken ct)
        {
            SetCalls++;
            using var reader = new StreamReader(stream);
            LastBytesAsText = reader.ReadToEnd();
            if (NextSetThrows is { } ex) { NextSetThrows = null; throw ex; }
            _face = "p.actor.image";
            return Task.FromResult<string?>(_face);
        }

        public Task<string?> GetAsync(PlatformActorId actorId, CancellationToken ct) => Task.FromResult(_face);
        public Task<IReadOnlyDictionary<Guid, string>> GetManyAsync(IReadOnlyCollection<PlatformActorId> actorIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
        public Task ClearAsync(PlatformActorId actorId, CancellationToken ct) { _face = null; return Task.CompletedTask; }
    }

    // The gallery stays on /practitioner/profile/edit — nothing here may lead into it.
    [Fact]
    public void Body_NeverRendersTheGallery_OrALinkIntoIt()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"),
            practitionerClient: new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria") });

        var cut = Render<PersonalInfoSettingsBody>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='profile-url']")));
        Assert.DoesNotContain("profile/edit", cut.Markup);
        Assert.Empty(cut.FindAll("[class*='gallery']"));
    }

    [Fact]
    public void ProfileUrl_IsShownInFull_WithScheme_AndHasNoHandleEditor()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"),
            practitionerClient: new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria") });

        var cut = Render<PersonalInfoSettingsBody>();

        cut.WaitForAssertion(() => Assert.EndsWith("/p/maria", cut.Find("[data-testid='profile-url']").TextContent));
        Assert.StartsWith("http", cut.Find("[data-testid='profile-url']").TextContent);
        Assert.Empty(cut.FindAll("input[name='practitioner-slug']"));
    }

    [Fact]
    public void CopyingTheProfileUrl_WritesTheFullUrl_ToTheClipboard_AndSaysSo()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"),
            practitionerClient: new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria") });
        var module = JSInterop.SetupModule($"./js/social-links.js?v={FlowOS.Web.AssetVersion.Current}");
        module.Setup<bool>("copyText", _ => true).SetResult(true);

        var cut = Render<PersonalInfoSettingsBody>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pinf-url-copy")));

        cut.Find(".pinf-url-copy").Click();

        cut.WaitForAssertion(() =>
        {
            var url = cut.Find("[data-testid='profile-url']").TextContent;
            Assert.Contains(module.Invocations, i => i.Identifier == "copyText" && (string?)i.Arguments[0] == url);
            Assert.False(string.IsNullOrWhiteSpace(cut.Find(".pinf-url-live").TextContent));
        });
    }

    // Facet isolation, both directions (#7059 DoD): a student never sees teacher fields, and a teacher
    // without the student host flag never sees the student-only link.
    [Fact]
    public void StudentFacet_SeesNoTeacherFields_ButGetsTheStudentLink()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"));

        var cut = Render<PersonalInfoSettingsBody>(p => p.Add(c => c.ShowSocialMediaLink, true));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='SocialMediaLink']")));
        Assert.Empty(cut.FindAll("[data-testid='profile-url']"));
        Assert.Empty(cut.FindAll(".pinf-url-copy"));
        Assert.Empty(cut.FindAll("input[name='practitioner-practice-since']"));
        Assert.Empty(cut.FindAll("textarea[name='practitioner-bio']"));
        Assert.Empty(cut.FindAll("input[name^='practitioner-social']"));
    }

    [Fact]
    public void TeacherFacet_SeesNoStudentLink_WhenTheHostDoesNotAskForIt()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"),
            practitionerClient: new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria") });

        var cut = Render<PersonalInfoSettingsBody>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='profile-url']")));
        Assert.Empty(cut.FindAll("input[name='SocialMediaLink']"));
    }

    // #7115/#7145/D52-P7 — the identity block: the avatar row, then name and city; the (practitioner-only) labelled socials sit below it, not in it.
    [Fact]
    public void IdentityBlock_HoldsAvatarNameCity_AndSocialsSitBelowIt_ForAPractitioner()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        WireUp(user, practitionerClient: new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria") });
        Services.AddSingleton<FlowOS.Web.Profile.IPersonAvatarClient>(
            new FakePersonAvatarClient(new Dictionary<Guid, string> { [user.Id] = "ref-123" }));

        var cut = Render<PersonalInfoSettingsBody>();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".pinf-top > .pinf-avatar-row .pinf-avatar-img"));
            Assert.Single(cut.FindAll(".pinf-top > .pinf-name input[name='DisplayName']"));
            Assert.Single(cut.FindAll(".pinf-top > .pinf-city"));
            Assert.Empty(cut.FindAll(".pinf-top .pinf-socials"));
            Assert.Single(cut.FindAll(".pinf-rows > .pinf-socials .sl"));
            Assert.Contains("Social links", cut.Find(".pinf-socials .pinf-label").TextContent);
        });
    }

    [Fact]
    public void IdentityBlock_ForAStudent_KeepsAvatarNameCity_AndNoSocials()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"));

        var cut = Render<PersonalInfoSettingsBody>();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".pinf-top > .pinf-avatar-row"));
            Assert.Single(cut.FindAll(".pinf-top > .pinf-name"));
            Assert.Single(cut.FindAll(".pinf-top > .pinf-city"));
        });
        Assert.Empty(cut.FindAll(".pinf-socials"));
    }

    [Fact]
    public void Body_NeverRendersAProfileLinkField()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"),
            practitionerClient: new SpyPractitionerClient { Profile = PractitionerWith(slug: "maria") });

        var cut = Render<PersonalInfoSettingsBody>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='profile-url']")));
        Assert.Empty(cut.FindAll("input[name='practitioner-slug']"));
        Assert.DoesNotContain("Profile link", cut.Markup);
    }

    private void WireUp(
        FlowOSUser? user,
        IPractitionerClient? practitionerClient = null,
        IPersonalInfoIdentityClient? identityClient = null,
        IStudentClient? studentClient = null)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "Someone") };
        if (user is not null) claims.Add(new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(principal));
        Services.AddSingleton<AuthenticationStateProvider>(new FixedAuthStateProvider(authState));
        Services.AddScoped<IPersonalInfoIdentityClient>(_ => identityClient ?? new SpyPersonalInfoIdentityClient(user));
        Services.AddSingleton<IPractitionerClient>(practitionerClient ?? new NullPractitionerClient());
        Services.AddSingleton<IStudentClient>(studentClient ?? new NullStudentClient());

        // #5602 — the city row is a PlaceSuggestField, which imports its JS module unconditionally on
        // first render (Photon is the always-on default, same reasoning as ProfileBioEditBodyTests):
        // every test in this class renders PersonalInfoSettingsBody, so every test needs this, not just
        // the city-specific ones below.
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule("./js/geo-suggest.js")
            .Setup<PlaceSuggestField.ResolvedPlace?>("resolve", _ => true)
            .SetResult(null);
    }

    // #4718 — records the value SetDisplayNameAsync was called with, so a test can assert the instant-apply
    // row actually reached the client rather than only checking the input's own value.
    // #5602 — extended with a settable `Profile` (so `_hasPractitionerProfile` reads true and the city row
    // can be exercised) and the same call-recording for SetLocationAsync.
    private sealed class SpyPractitionerClient : IPractitionerClient
    {
        public string? LastDisplayName { get; private set; }
        public PractitionerProfileDto? Profile { get; set; }
        public string? LastLocation { get; private set; }

        // #5793 — set to a known DomainErrorCodes value to make SetDisplayNameAsync throw the same way
        // the real aggregate refuses a rejected name, so the refusal path can be exercised.
        public string? RejectDisplayNameWith { get; set; }

        // #6958 — the practitioner profile block's writes, recorded so a test can assert the instant-apply
        // rows reached the client.
        public string? LastSlug { get; private set; }
        public bool SlugAvailable { get; set; } = true;
        public string? LastBio { get; private set; }
        public bool BioWasSet { get; private set; }
        public int? LastPracticeSince { get; private set; }
        public bool PracticeSinceWasSet { get; private set; }
        public IReadOnlyDictionary<SocialNetwork, string?>? LastSocialLinks { get; private set; }

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Profile);
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
        {
            if (RejectDisplayNameWith is { } code)
                throw new InvalidOperationException(code);

            LastDisplayName = displayName;
            return Task.FromResult(new PractitionerProfileDto(
                Guid.NewGuid(), actorId.Value, displayName, "slug", "Active", [], [], null, null, DateTimeOffset.UtcNow));
        }
        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
        {
            LastSlug = slug;
            return Task.CompletedTask;
        }
        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(SlugAvailable);
        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> ActivateProfileAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisciplinesAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddDisciplineAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveDisciplineAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string name, CancellationToken cancellationToken) => throw new NotSupportedException();
        public IReadOnlyList<FlowOS.BuildingBlocks.Domain.Taxonomy.DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];
        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
        {
            LastLocation = city;
            return Task.FromResult(Profile!);
        }
        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId actorId, string? bio, CancellationToken cancellationToken)
        {
            LastBio = bio;
            BioWasSet = true;
            return Task.FromResult(Profile!);
        }
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken cancellationToken)
        {
            LastPracticeSince = year;
            PracticeSinceWasSet = true;
            return Task.FromResult(Profile!);
        }
        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken cancellationToken)
        {
            LastSocialLinks = new Dictionary<SocialNetwork, string?>(links);
            return Task.FromResult(Profile!);
        }
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> ReorderGalleryAsync(PlatformActorId actorId, IReadOnlyList<string> itemRefs, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    // #4718 — RenameFacetsAsync (AccountEndpoints.cs) calls this for real now that Display name is
    // instant-apply; it must fail the same way the real client does for an actor with no practitioner
    // profile (a caught, swallowed InvalidOperationException), not NotSupportedException, which
    // RenameFacetsAsync's catch filter does not — and cannot — match.
    private sealed class NullPractitionerClient : IPractitionerClient
    {
        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(true);
        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<PractitionerProfileDto?>(null);
        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> ActivateProfileAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisciplinesAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddDisciplineAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveDisciplineAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string name, CancellationToken cancellationToken) => throw new NotSupportedException();
        public IReadOnlyList<FlowOS.BuildingBlocks.Domain.Taxonomy.DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];
        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Practitioner.ProfileNotFound);
        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId actorId, string? bio, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> ReorderGalleryAsync(PlatformActorId actorId, IReadOnlyList<string> itemRefs, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(null);
        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken) => throw new NotSupportedException();
        // Same reasoning as NullPractitionerClient.SetDisplayNameAsync above — "student.profile_not_found"
        // is the literal RenameFacetsAsync.StudentHasNothingToRename checks for (no DomainErrorCodes entry
        // exists for the Relationships module yet, per AccountEndpoints.cs's own comment).
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new InvalidOperationException("student.profile_not_found");
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    // #5602 (review follow-up, PR #5685) — the student-facet mirror of SpyPractitionerClient above, so
    // the student-only and both-facets city-write branches of OnLocationChangedAsync can be exercised
    // rather than left to NullStudentClient's throws.
    private sealed class SpyStudentClient : IStudentClient
    {
        public StudentProfileDto? Profile { get; set; }
        public string? LastLocation { get; private set; }

        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Profile);
        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
        {
            LastLocation = city;
            return Task.FromResult(Profile!);
        }
        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FixedAuthStateProvider(Task<AuthenticationState> state) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => state;
    }

    // #5720 — replaces the old UserManager/IUserStore doubles now that the row reads/writes through
    // IPersonalInfoIdentityClient instead of injecting UserManager directly (the ADR-0014 fix). Mutates
    // the same FlowOSUser instance the test holds, so assertions against `user.SocialMediaLink` still
    // observe the write.
    private sealed class SpyPersonalInfoIdentityClient(FlowOSUser? user) : IPersonalInfoIdentityClient
    {
        public Task<PersonalInfoSnapshot?> GetSnapshotAsync(Guid userId, CancellationToken cancellationToken)
            => Task.FromResult(user is null ? null : new PersonalInfoSnapshot(user.SocialMediaLink?.Value));

        public Task<IdentityResult?> SetSocialMediaLinkAsync(Guid userId, SocialMediaLink? link, CancellationToken cancellationToken)
        {
            if (user is null) return Task.FromResult<IdentityResult?>(null);

            if (link is null)
                user.ClearSocialMediaLink();
            else
                user.SetSocialMediaLink(link.Value);

            return Task.FromResult<IdentityResult?>(IdentityResult.Success);
        }
    }
}
