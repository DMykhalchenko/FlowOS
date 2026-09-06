using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Seeding;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using Xunit;

namespace FlowOS.Tests.Component;

// #2182 — the linked-account provider rows ride the shared AssistRow row-law (component-canon §6a):
// icon avatar · provider title · linked-state detail · native link/unlink POST form as the trailing
// action. No chevron-nav rows, no .flow-panel card.
public sealed class SecuritySettingsBodyTests : FlowOSTestContext
{
    [Fact]
    public void RendersProviderRows_AsAssistRows_WithLinkUnlinkTrailingForms()
    {
        // Google linked, Facebook not — and both providers configured on this installation.
        WireUp(
            FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"),
            [new UserLoginInfo("Google", "g-123", "Google")],
            "Google", "Facebook");

        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() =>
        {
            // Two provider rows on the AssistRow row-law — no chevron-nav, no boxed panel card.
            Assert.Equal(2, cut.FindAll(".sec-list .asr").Count);
            Assert.Empty(cut.FindAll(".flow-panel"));
            Assert.Empty(cut.FindAll(".asr-chev"));   // each chevron is replaced by a trailing form

            // Google is linked → its trailing action is the unlink POST in danger tone.
            var unlink = cut.Find("form[action=\"/account/unlink-google\"] button.sec-edit");
            Assert.Contains("sec-edit--danger", unlink.GetAttribute("class"));

            // Facebook is not linked → its trailing action is the (neutral) link POST.
            Assert.Single(cut.FindAll("form[action=\"/account/link-facebook\"] button.sec-edit"));
        });
    }

    [Fact]
    public void WhileLoading_ShowsLoadingLine_NoRows()
    {
        // GetUserAsync returns null → logins stay null → loading state, no rows.
        WireUp(user: null, logins: null);

        var cut = Render<SecuritySettingsBody>();

        Assert.Single(cut.FindAll(".sec-loading"));
        Assert.Empty(cut.FindAll(".sec-list .asr"));
    }

    // #3842 — an unconfigured provider was still rendered as a live "Link Google" button. Clicking it
    // reached Results.Challenge for a scheme nobody registered, which throws: HTTP 500, empty body, blank
    // page. Configuration is what decides whether the door exists, so the row must ask.
    [Fact]
    public void UnconfiguredProvider_OffersNoLinkButton_AndReadsAsUnavailable()
    {
        // Neither scheme registered — exactly staging's state (Auth:Social:* unset).
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), []);

        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() =>
        {
            // The rows stay — a vanished row reads as "no such feature" — but no link door is offered.
            Assert.Equal(2, cut.FindAll(".sec-list .asr").Count);
            Assert.Empty(cut.FindAll("form[action=\"/account/link-google\"]"));
            Assert.Empty(cut.FindAll("form[action=\"/account/link-facebook\"]"));
            Assert.DoesNotContain("Link Google", cut.Markup);
            Assert.DoesNotContain("Link Facebook", cut.Markup);

            // And it says so rather than sitting silently blank. Read the row's own detail line — the
            // section header is "Linked accounts", so a substring search over the whole markup would pass
            // on the header alone and assert nothing.
            Assert.Equal(
                ["Unavailable", "Unavailable"],
                cut.FindAll(".sec-list .asr-detail").Select(e => e.TextContent.Trim()));
        });
    }

    [Fact]
    public void OneConfiguredProvider_OffersOnlyThatLinkButton()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), [], "Google");

        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll("form[action=\"/account/link-google\"]"));
            Assert.Empty(cut.FindAll("form[action=\"/account/link-facebook\"]"));

            // Google connectable, Facebook absent from the deployment — in row order.
            Assert.Equal(
                ["Not linked", "Unavailable"],
                cut.FindAll(".sec-list .asr-detail").Select(e => e.TextContent.Trim()));
        });
    }

    // Linked outranks unavailable. Pulling the credentials must not strand a binding the user already made:
    // unlinking removes a stored row and never talks to the provider, so it cannot fail for a missing scheme.
    [Fact]
    public void LinkedProvider_StaysUnlinkable_AfterItsCredentialsAreRemoved()
    {
        WireUp(
            FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"),
            [new UserLoginInfo("Google", "g-123", "Google")]);

        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll("form[action=\"/account/unlink-google\"] button.sec-edit"));
            Assert.Equal(
                ["Linked", "Unavailable"],
                cut.FindAll(".sec-list .asr-detail").Select(e => e.TextContent.Trim()));
        });
    }

    // #4718 — the canon violation itself: three native `<form method="post">` + submit-button rows on a
    // surface whose page canon (#2132) ratified "no dock, each row saves itself inline." Two of the three
    // (Display name, Phone number) are fixed here to instant-apply, matching StudioSettingsBody (#2648);
    // Password stays native POST for a stated technical reason (SignInManager.RefreshSignInAsync's
    // auth-cookie write), not because "it was always the pattern" — see the component spec.
    [Fact]
    public void PersonalInfoRows_HaveNoNativeFormOrSaveButton()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), []);

        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() =>
        {
            // The exact two forms #4718 removed.
            Assert.Empty(cut.FindAll("form[action='/account/update-display-name']"));
            Assert.Empty(cut.FindAll("form[action='/account/update-phone-number']"));
            // The fields still render — just without their own submit control.
            Assert.Single(cut.FindAll("input[name='DisplayName']"));
            Assert.Single(cut.FindAll("input[name='PhoneNumber']"));
        });

        // The rows that stay native-POST, each for the SAME stated reason rather than by analogy: the write
        // bumps the Identity SecurityStamp, so RefreshSignInAsync must re-issue the auth cookie, which a
        // circuit cannot do past the handshake. Password since #4718, Email since #5015.
        Assert.Single(cut.FindAll("form[action='/account/change-password']"));
        Assert.Single(cut.FindAll("form[action='/account/change-email']"));
    }

    // #5015 — the row that did not exist. A host registered with a mistyped address and neither she nor
    // anyone else could correct it; the letter went, correctly, to an address she does not read.
    [Fact]
    public void EmailRow_RendersTheAccountsAddress_AsANativePostRow()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), []);

        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() =>
        {
            var field = cut.Find("form[action='/account/change-email'] input[name='Email']");
            Assert.Equal("someone@studio.test", field.GetAttribute("value"));
            // A row you cannot submit is the defect this issue is about, one layer up.
            Assert.Single(cut.FindAll("form[action='/account/change-email'] button[type='submit']"));
        });
    }

    // The visible half of the re-authentication gate found in review. The endpoint refuses without it
    // regardless, but a form that does not ASK for the password turns that refusal into a dead button —
    // the person presses «Змінити пошту» and is told their password is wrong, having been asked for none.
    [Fact]
    public void EmailRow_AsksForTheCurrentPassword_WhenTheAccountHasOne()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), [],
            userStore: new PhoneCapableUserStore());

        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(
                "form[action='/account/change-email'] input[name='CurrentPassword']"));
            // The positive half in the same run: the row it guards is present, so a passing assertion
            // above cannot be a selector that matched nothing in a form that never rendered.
            Assert.Single(cut.FindAll("form[action='/account/change-email'] input[name='Email']"));
        });
    }

    // #5138, caught in review by Zenbook — asserted by RENDER, not by the handler: ASP.NET Core's Blazor
    // form-data mapper requires the CurrentPassword key present in the POST body regardless of C#-level
    // nullability or defaults on ChangePasswordRequest, so the fact that must hold is about the markup
    // this component emits, not about AccountEndpoints.HandleAddPassword's own binding. Before this, the
    // branch existed only as an inline comment a future reader could delete as dead-looking markup —
    // omitting the field entirely (what rendered before #5138) 400'd AddPasswordAsync on every submit for
    // exactly the account this branch exists for.
    [Fact]
    public void PasswordForm_CarriesAHiddenCurrentPasswordField_WhenTheAccountHasNone()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("social@studio.test"), "social@studio.test"), [],
            userStore: new NoPasswordUserStore());

        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() =>
        {
            var input = cut.Find("form[action='/account/change-password'] input[name='CurrentPassword']");
            Assert.Equal("hidden", input.GetAttribute("type"));
            Assert.Equal("", input.GetAttribute("value"));
        });
    }

    // The resend is the only way back through the #4787 booking gate once EmailConfirmed is false, so its
    // presence is the load-bearing half — a row that reports the state and offers no remedy is what the
    // verify-email page already had, and what this issue was filed to fix.
    [Fact]
    public void UnconfirmedEmail_SaysSo_AndOffersTheResend()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("unconfirmed@studio.test"), "unconfirmed@studio.test");
        user.EmailConfirmed = false;
        WireUp(user, []);

        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("sec-email-confirmed", cut.Markup);
            // The form is a sibling of the note, not its parent (a <form> inside a <p> is auto-closed by
            // the parser), so the two halves are asserted separately — and the button's form="…" must name
            // the form that exists, or the key submits nothing and looks exactly like a working one.
            var form = cut.Find("form[action='/account/resend-confirmation']");
            var button = cut.Find(".sec-email-verify button[type='submit']");
            Assert.Equal(form.GetAttribute("id"), button.GetAttribute("form"));
        });
    }

    [Fact]
    public void ConfirmedEmail_ShowsTheQuietLine_AndNoResend()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("confirmed@studio.test"), "confirmed@studio.test");
        user.EmailConfirmed = true;
        WireUp(user, []);

        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("sec-email-confirmed", cut.Markup);
            Assert.Empty(cut.FindAll("form[action='/account/resend-confirmation']"));
        });
    }

    [Fact]
    public void ChangingDisplayName_CommitsInline_ThroughPractitionerClient_NoPageNavigation()
    {
        var spyPractitioner = new SpyPractitionerClient();
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), [], practitionerClient: spyPractitioner);

        var cut = Render<SecuritySettingsBody>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='DisplayName']")));

        cut.Find("input[name='DisplayName']").Change("New Name");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("New Name", spyPractitioner.LastDisplayName);
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    [Fact]
    public void BlankDisplayName_ShowsInlineError_NeverCallsTheClient()
    {
        var spyPractitioner = new SpyPractitionerClient();
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), [], practitionerClient: spyPractitioner);

        var cut = Render<SecuritySettingsBody>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='DisplayName']")));

        cut.Find("input[name='DisplayName']").Change("   ");

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Null(spyPractitioner.LastDisplayName);
    }

    // #5138 (DEC-116/DEC-117, reversed) — the row used to commit `Change` straight through
    // UserManager.SetPhoneNumberAsync; this is the control that proves the write path is actually gone,
    // not merely that a button is missing. A disabled input's own `disabled` attribute stops a real
    // browser from ever firing this event, but bUnit dispatches it directly against the component, which
    // is exactly why this is the test that would catch a write path silently left wired underneath.
    [Fact]
    public void PhoneNumberField_IsDisabled_AndCannotBeChangedThroughUserManager()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        var store = new PhoneCapableUserStore();
        WireUp(user, [], userStore: store);

        var cut = Render<SecuritySettingsBody>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='PhoneNumber']")));

        var input = cut.Find("input[name='PhoneNumber']");
        Assert.True(input.HasAttribute("disabled"));

        input.Change("+380501234567");

        // Nothing happened: no write reached the store, and the row shows no success/error banner at all
        // — the control for "no write happened" rather than "a write happened and failed silently."
        cut.WaitForAssertion(() =>
        {
            Assert.Null(store.SavedPhoneNumber);
            Assert.DoesNotContain("flow-inline-message-success", cut.Markup);
        });
    }

    // #5138 — the case the read-only field would otherwise leave silent: no verification bot configured
    // (the WireUp default — see FlowOSTestContext's NullPlatformTelegramVerificationClient), so neither
    // the "verify via Telegram" line nor the "verified" line renders, and a disabled field with no stated
    // reason next to it is a hidden door (#3842), not a closed one.
    [Fact]
    public void PhoneNumberField_ShowsReadOnlyReason_WhenNoVerificationBotIsConfigured()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), []);

        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sec-phone-verify")));
        Assert.DoesNotContain("sec-edit", cut.Find(".sec-phone-verify").InnerHtml);
    }

    // The verified state still renders correctly once the field can no longer be edited away from it —
    // there is no longer a "change drops verification" path to test, only that the state persists.
    [Fact]
    public void PhoneNumberField_StaysVerified_WhenAlreadyConfirmed()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        user.PhoneNumber = "+380501110000";
        user.PhoneNumberConfirmed = true;
        WireUp(user, [], userStore: new PhoneCapableUserStore());
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(
            _ => new AvailablePhoneVerificationClient());

        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() => Assert.Contains("sec-phone-verified", cut.Markup));
    }

    private sealed class AvailablePhoneVerificationClient : FlowOS.Web.Telegram.IPlatformTelegramVerificationClient
    {
        public bool IsAvailable => true;

        public Task<FlowOS.Web.Telegram.PlatformPhoneVerificationInvite> IssueAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Telegram.PlatformPhoneVerificationInvite("https://t.me/bot?start=x"));
    }

    // #4789 — the row is gated by the HOST PAGE, not by facet: this body is shared with the Practitioner
    // and Admin settings pages, which must not render it. A gate nobody tests is a gate that silently
    // stops holding, and the failure is invisible (an extra field, not an error).
    [Fact]
    public void SocialMediaLinkRow_IsAbsent_WhenTheHostPageDoesNotAskForIt()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), []);

        var cut = Render<SecuritySettingsBody>();

        // The control that proves the gate holds is the input; assert the peer rows rendered too, so a
        // body that failed to render at all cannot pass this test by being empty.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='PhoneNumber']")));
        Assert.Empty(cut.FindAll("input[name='SocialMediaLink']"));
    }

    [Fact]
    public void SocialMediaLinkRow_RendersTheStoredValue_WhenTheHostPageAsksForIt()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        user.SetSocialMediaLink(SocialMediaLink.Create("https://instagram.com/someone"));
        WireUp(user, [], userStore: new PhoneCapableUserStore());

        var cut = Render<SecuritySettingsBody>(ps => ps.Add(p => p.ShowSocialMediaLink, true));

        cut.WaitForAssertion(() => Assert.Equal(
            "https://instagram.com/someone",
            cut.Find("input[name='SocialMediaLink']").GetAttribute("value")));
    }

    [Fact]
    public void ChangingSocialMediaLink_CommitsInline_ThroughUserManager()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        WireUp(user, [], userStore: new PhoneCapableUserStore());

        var cut = Render<SecuritySettingsBody>(ps => ps.Add(p => p.ShowSocialMediaLink, true));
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
        WireUp(user, [], userStore: new PhoneCapableUserStore());

        var cut = Render<SecuritySettingsBody>(ps => ps.Add(p => p.ShowSocialMediaLink, true));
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
        WireUp(user, [], userStore: new PhoneCapableUserStore());

        var cut = Render<SecuritySettingsBody>(ps => ps.Add(p => p.ShowSocialMediaLink, true));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='SocialMediaLink']")));

        cut.Find("input[name='SocialMediaLink']").Change("not-a-url");

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        // Rejecting the new value must not destroy the old one — the row is not a delete button.
        Assert.Equal("https://instagram.com/someone", user.SocialMediaLink?.Value);
    }

    private void WireUp(
        FlowOSUser? user,
        IList<UserLoginInfo>? logins,
        params string[] configuredProviders)
        => WireUp(user, logins, configuredProviders, practitionerClient: null, userStore: null);

    private void WireUp(
        FlowOSUser? user,
        IList<UserLoginInfo>? logins,
        IPractitionerClient? practitionerClient = null,
        IUserStore<FlowOSUser>? userStore = null)
        => WireUp(user, logins, [], practitionerClient, userStore);

    private void WireUp(
        FlowOSUser? user,
        IList<UserLoginInfo>? logins,
        string[] configuredProviders,
        IPractitionerClient? practitionerClient,
        IUserStore<FlowOSUser>? userStore)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Someone")], "test"));
        var authState = Task.FromResult(new AuthenticationState(principal));
        Services.AddSingleton<AuthenticationStateProvider>(new FixedAuthStateProvider(authState));
        Services.AddSingleton<UserManager<FlowOSUser>>(new FakeUserManager(user, logins, userStore ?? new NullUserStore()));
        Services.AddSingleton<IAuthenticationSchemeProvider>(
            new FakeAuthenticationSchemeProvider(configuredProviders));
        // #3887 — the body now also asks whether the actor has a Practitioner/Student profile to prefill
        // the display name from. Neither has one in these tests — profile-editing behaviour is covered by
        // dedicated handler/domain tests, not here.
        Services.AddSingleton<IPractitionerClient>(practitionerClient ?? new NullPractitionerClient());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
    }

    // #4718 — records the value SetDisplayNameAsync was called with, so a test can assert the instant-apply
    // row actually reached the client rather than only checking the input's own value.
    private sealed class SpyPractitionerClient : IPractitionerClient
    {

        // #5129 — the owner-editable public handle. Not exercised here; the body only calls SetSlugAsync
        // when the value actually changed, so an untouched slug never reaches this.
        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(true);
        public string? LastDisplayName { get; private set; }

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<PractitionerProfileDto?>(null);
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
        {
            LastDisplayName = displayName;
            return Task.FromResult(new PractitionerProfileDto(
                Guid.NewGuid(), actorId.Value, displayName, "slug", "Active", [], [], null, null, DateTimeOffset.UtcNow));
        }
        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> ActivateProfileAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisciplinesAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddDisciplineAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveDisciplineAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string name, CancellationToken cancellationToken) => throw new NotSupportedException();
        public IReadOnlyList<FlowOS.BuildingBlocks.Domain.Taxonomy.DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];
        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId actorId, string? bio, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDefaultGalleryItemAsync(PlatformActorId actorId, string? itemRef, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.Practitioner.Application.Queries.PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    // #4718 — the phone-number row now calls UserManager.SetPhoneNumberAsync directly (no HTTP redirect to
    // net an IdentityResult failure into). Needs a store that actually implements IUserPhoneNumberStore,
    // unlike NullUserStore below (which throws NotSupportedException-by-omission via UserManager's own
    // SupportsUserPhoneNumber gate) — that gate is exactly what would silently swallow this row's write if
    // the fake didn't support it.
    private sealed class PhoneCapableUserStore : IUserStore<FlowOSUser>, IUserPasswordStore<FlowOSUser>, IUserPhoneNumberStore<FlowOSUser>
    {
        public string? SavedPhoneNumber { get; private set; }

        public Task SetPasswordHashAsync(FlowOSUser user, string? passwordHash, CancellationToken ct) => Task.CompletedTask;
        public Task<string?> GetPasswordHashAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult<string?>("hash");
        public Task<bool> HasPasswordAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult(true);

        public Task SetPhoneNumberAsync(FlowOSUser user, string? phoneNumber, CancellationToken ct)
        {
            SavedPhoneNumber = phoneNumber;
            return Task.CompletedTask;
        }
        public Task<string?> GetPhoneNumberAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult(SavedPhoneNumber);
        public Task<bool> GetPhoneNumberConfirmedAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult(false);
        public Task SetPhoneNumberConfirmedAsync(FlowOSUser user, bool confirmed, CancellationToken ct) => Task.CompletedTask;

        public void Dispose() { }
        public Task<string> GetUserIdAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult(user.Id.ToString());
        // UserManager.SetPhoneNumberAsync -> UpdateUserAsync -> UpdateNormalizedUserNameAsync reads/writes
        // these on every call, not just on an explicit rename — a store that throws here fails EVERY write,
        // not only a username change. NullUserStore's throw-by-default was safe only because no test ever
        // reached UpdateAsync's internals; this store does, since #4718 made phone number a real write.
        public Task<string?> GetUserNameAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult<string?>(user.Email);
        public Task SetUserNameAsync(FlowOSUser user, string? userName, CancellationToken ct) => Task.CompletedTask;
        public Task<string?> GetNormalizedUserNameAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult<string?>(user.Email?.ToUpperInvariant());
        public Task SetNormalizedUserNameAsync(FlowOSUser user, string? normalizedName, CancellationToken ct) => Task.CompletedTask;
        public Task<IdentityResult> CreateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult(IdentityResult.Success);
        public Task<IdentityResult> DeleteAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByIdAsync(string userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByNameAsync(string normalizedUserName, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class NullPractitionerClient : IPractitionerClient
    {

        // #5129 — the owner-editable public handle; not exercised by this component.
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
        // #4718 — RenameFacetsAsync (AccountEndpoints.cs) calls this for real now that the Personal info
        // row is instant-apply; it must fail the same way the real client does for an actor with no
        // practitioner profile (a caught, swallowed InvalidOperationException), not NotSupportedException,
        // which RenameFacetsAsync's catch filter does not — and cannot — match.
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Practitioner.ProfileNotFound);
        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId actorId, string? bio, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDefaultGalleryItemAsync(PlatformActorId actorId, string? itemRef, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.Practitioner.Application.Queries.PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken cancellationToken) => throw new NotSupportedException();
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

    private sealed class FixedAuthStateProvider(Task<AuthenticationState> state) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => state;
    }

    // Minimal UserManager double — GetUserAsync/GetLoginsAsync are answered from the ctor values so the
    // store is never touched.
    private sealed class FakeUserManager(FlowOSUser? user, IList<UserLoginInfo>? logins, IUserStore<FlowOSUser> store) : UserManager<FlowOSUser>(
        store, null!, null!, [], [], null!, null!, null!, null!)
    {
        public override Task<FlowOSUser?> GetUserAsync(ClaimsPrincipal principal) => Task.FromResult(user);

        public override Task<IList<UserLoginInfo>> GetLoginsAsync(FlowOSUser u)
            => Task.FromResult(logins ?? []);
    }

    // #2649 — the body now asks HasPasswordAsync (a social-signup user has no password, and must be offered
    // "set" rather than "change"). Identity routes that through IUserPasswordStore, so a store that does not
    // implement it throws. The fake stands in for a real store; it has to be able to answer the question.
    private sealed class NullUserStore : IUserStore<FlowOSUser>, IUserPasswordStore<FlowOSUser>
    {
        public Task SetPasswordHashAsync(FlowOSUser user, string? passwordHash, CancellationToken ct) => Task.CompletedTask;
        public Task<string?> GetPasswordHashAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult<string?>("hash");
        public Task<bool> HasPasswordAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult(true);

        public void Dispose() { }
        public Task<string> GetUserIdAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetUserNameAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetUserNameAsync(FlowOSUser user, string? userName, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetNormalizedUserNameAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetNormalizedUserNameAsync(FlowOSUser user, string? normalizedName, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> CreateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> DeleteAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByIdAsync(string userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByNameAsync(string normalizedUserName, CancellationToken ct) => throw new NotSupportedException();
    }

    // #5138 — the other side of NullUserStore's HasPasswordAsync=true: a social-signup account with no
    // password to change, the branch SecuritySettingsBody.razor's hidden CurrentPassword input exists for.
    private sealed class NoPasswordUserStore : IUserStore<FlowOSUser>, IUserPasswordStore<FlowOSUser>
    {
        public Task SetPasswordHashAsync(FlowOSUser user, string? passwordHash, CancellationToken ct) => Task.CompletedTask;
        public Task<string?> GetPasswordHashAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult<string?>(null);
        public Task<bool> HasPasswordAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult(false);

        public void Dispose() { }
        public Task<string> GetUserIdAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetUserNameAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetUserNameAsync(FlowOSUser user, string? userName, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetNormalizedUserNameAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetNormalizedUserNameAsync(FlowOSUser user, string? normalizedName, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> CreateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> DeleteAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByIdAsync(string userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByNameAsync(string normalizedUserName, CancellationToken ct) => throw new NotSupportedException();
    }

    // #5153 — the gate owes an explanation, and it shipped without one. The owner's first live look
    // reported «не совсем понятно что требуется ввести номер телефона для разблокировки»: every
    // category dimmed, the dock locked, and nothing on screen saying those were one fact.
    [Fact]
    public void WhileTheKeyGateHolds_TheSurfaceExplainsWhy()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("held@studio.test"), "held@studio.test"), []);
        Services.GetRequiredService<FlowOS.Web.Components.ShellGateState>().SetHardGate(true, "security");

        var cut = Render<SecuritySettingsBody>();

        Assert.NotEmpty(cut.FindAll(".sec-gate"));
    }

    // The control, and it is the half that matters more here: a banner that shows ALWAYS would pass the
    // test above while telling every person who ever opens their own settings that the product is
    // locked — a worse defect than the silence it replaces, and one no screenshot of the gated state
    // would reveal.
    [Fact]
    public void WithNoGateHolding_TheSurfaceSaysNothingAboutBeingLocked()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("free@studio.test"), "free@studio.test"), []);

        var cut = Render<SecuritySettingsBody>();

        Assert.Empty(cut.FindAll(".sec-gate"));
    }

    // The gate can also be held by the DISCIPLINES gate, which is satisfied elsewhere entirely. Showing
    // a phone-number instruction to someone held for disciplines would send them to the wrong control.
    [Fact]
    public void WhileANonKeyGateHolds_ThisSurfaceStaysQuiet()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("held@studio.test"), "held@studio.test"), []);
        Services.GetRequiredService<FlowOS.Web.Components.ShellGateState>().SetHardGate(true, "disciplines");

        var cut = Render<SecuritySettingsBody>();

        Assert.Empty(cut.FindAll(".sec-gate"));
    }
}
