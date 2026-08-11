using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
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
            FlowOSUser.CreatePlatformUser("someone@studio.test"),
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
        WireUp(FlowOSUser.CreatePlatformUser("someone@studio.test"), []);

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
        WireUp(FlowOSUser.CreatePlatformUser("someone@studio.test"), [], "Google");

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
            FlowOSUser.CreatePlatformUser("someone@studio.test"),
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

    private void WireUp(
        FlowOSUser? user,
        IList<UserLoginInfo>? logins,
        params string[] configuredProviders)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Someone")], "test"));
        var authState = Task.FromResult(new AuthenticationState(principal));
        Services.AddSingleton<AuthenticationStateProvider>(new FixedAuthStateProvider(authState));
        Services.AddSingleton<UserManager<FlowOSUser>>(new FakeUserManager(user, logins));
        Services.AddSingleton<IAuthenticationSchemeProvider>(
            new FakeAuthenticationSchemeProvider(configuredProviders));
        // #3887 — the body now also asks whether the actor has a Practitioner/Student profile to prefill
        // the display name from. Neither has one in these tests — profile-editing behaviour is covered by
        // dedicated handler/domain tests, not here.
        Services.AddSingleton<IPractitionerClient>(new NullPractitionerClient());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
    }

    private sealed class NullPractitionerClient : IPractitionerClient
    {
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
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) => throw new NotSupportedException();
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
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FixedAuthStateProvider(Task<AuthenticationState> state) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => state;
    }

    // Minimal UserManager double — GetUserAsync/GetLoginsAsync are answered from the ctor values so the
    // store is never touched.
    private sealed class FakeUserManager(FlowOSUser? user, IList<UserLoginInfo>? logins) : UserManager<FlowOSUser>(
        new NullUserStore(), null!, null!, [], [], null!, null!, null!, null!)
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
}
