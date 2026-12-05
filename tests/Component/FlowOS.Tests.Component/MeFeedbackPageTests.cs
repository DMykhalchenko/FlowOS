// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Feedback;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #5604 — the signed-in feedback form must not ASK for name/email at all: they travel as hidden
// fields, resolved once from the account (claims email + Student/Practitioner display name), never a
// visible input. Mirrors FeedbackFormStateTests' render-state coverage for the public counterpart.
public sealed class MeFeedbackPageTests : FlowOSTestContext
{
    private readonly PlatformActorId _actorId = new(Guid.NewGuid());
    private readonly FlowOS.Web.Account.IAccountIdentityReader _identities = NSubstitute.Substitute.For<FlowOS.Web.Account.IAccountIdentityReader>();
    private bool _identitiesRegistered;

    [Fact]
    public void Default_RendersOnlyTheMessageField_NoVisibleNameOrEmail()
    {
        Services.AddSingleton<IStudentClient>(new FakeStudentClient("Margaret Atwood"));
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient(profile: null));

        var cut = RenderPage("/me/feedback");

        Assert.Empty(cut.FindAll("input[name=Name]:not([type=hidden])"));
        Assert.Empty(cut.FindAll("input[name=Email]:not([type=hidden])"));
        Assert.NotNull(cut.Find("textarea[name=Message]"));
        Assert.Empty(cut.FindAll(".mf-done"));
    }

    [Fact]
    public void Default_ResolvesHiddenFields_FromClaimEmail_AndStudentDisplayName()
    {
        Services.AddSingleton<IStudentClient>(new FakeStudentClient("Margaret Atwood"));
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient(profile: null));

        var cut = RenderPage("/me/feedback", email: "margaret@example.com");

        Assert.Equal("Margaret Atwood", cut.Find("input[name=Name]").GetAttribute("value"));
        Assert.Equal("margaret@example.com", cut.Find("input[name=Email]").GetAttribute("value"));
    }

    // #4375 — every account is provisioned as a Student, so the Student profile is the primary
    // source; a Teacher-only display name is the fallback, same order LinkedClientIdentityResolver
    // already establishes for a first booking.
    // #12190 — an address typed into the account and never confirmed is not where a reply goes: the claim alone prefills nothing.
    [Fact]
    public void Default_AnAddressNeverConfirmed_IsNotPrefilled()
    {
        WithAccount();

        var cut = RenderPage("/me/feedback", email: "margaret@example.com", confirmed: false);

        Assert.True(string.IsNullOrEmpty(cut.Find("input[name=Email]").GetAttribute("value")));
        Assert.Equal("Margaret Atwood", cut.Find("input[name=Name]").GetAttribute("value"));
    }

    [Fact]
    public void Default_FallsBackToPractitionerDisplayName_WhenNoStudentProfile()
    {
        Services.AddSingleton<IStudentClient>(new FakeStudentClient(displayName: null));
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient(profile: "Teacher Only"));

        var cut = RenderPage("/me/feedback", email: "teacher@example.com");

        Assert.Equal("Teacher Only", cut.Find("input[name=Name]").GetAttribute("value"));
    }

    [Fact]
    public void Default_HasTheDesktopHeadAndThePhoneHead_EachOnce_AsBoardsDeskFeedbackFormAndFeedbackFormDraw()
    {
        Services.AddSingleton<IStudentClient>(new FakeStudentClient("Margaret Atwood"));
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient(profile: null));

        var cut = RenderPage("/me/feedback");

        Assert.Equal("What happened?", cut.Find("h1.mf-phone-only").TextContent.Trim());
        Assert.Equal("Write to us", cut.Find("h1.mf-title--desk").TextContent.Trim());
        Assert.Equal("What happened?", cut.Find("h2.mf-panel-title").TextContent.Trim());
        Assert.Contains("We read every message", cut.Find("p.mf-intro").TextContent);
    }

    [Fact]
    public void Done_HasTheDesktopLeftColumn_BesideThePanelTitle()
    {
        Services.AddSingleton<IStudentClient>(new FakeStudentClient("Margaret Atwood"));
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient(profile: null));

        var cut = RenderPage("/me/feedback?done=1&n=2041");

        Assert.Equal("Feedback sent", cut.Find(".mf-head h1.mf-title--desk").TextContent.Trim());
        Assert.Single(cut.FindAll("h2.mf-done-title--desk"));
        Assert.Single(cut.FindAll("h1.mf-done-title.mf-phone-only"));
    }

    [Fact]
    public void Done_RendersConfirmation_AndHidesForm()
    {
        Services.AddSingleton<IStudentClient>(new FakeStudentClient("Margaret Atwood"));
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient(profile: null));

        var cut = RenderPage("/me/feedback?done=1");

        Assert.NotNull(cut.Find(".mf-done"));
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public void Form_HasOneKeyInTheDock_AndBackIsALinkOnThePage()
    {
        Services.AddSingleton<IStudentClient>(new FakeStudentClient("Margaret Atwood"));
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient(profile: null));

        var cut = RenderPage("/me/feedback");

        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!);
        Assert.Equal(DockKeyKind.Primary, key.Kind);
        Assert.NotNull(cut.Find("button.mf-back"));
        Assert.Single(cut.FindAll(".fpa-key"));
    }

    [Fact]
    public void Done_HasOneKeyInTheDock_ToTheFeed()
    {
        Services.AddSingleton<IStudentClient>(new FakeStudentClient("Margaret Atwood"));
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient(profile: null));

        RenderPage("/me/feedback?done=1");

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Single(dock.Current!.Keys!);
    }

    [Fact]
    public void Error_KeepsTheHiddenFieldsFromTheRoundTrip_AndMarksOnlyMessage()
    {
        // On an error round-trip, FeedbackEndpoints.BuildErrorRedirect already echoes back the
        // server-resolved name/email — they must win over a second profile lookup (OnInitializedAsync's
        // own guard), so the fakes below are never even called for GetOwnProfileAsync.
        Services.AddSingleton<IStudentClient>(new ThrowingStudentClient());
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient(profile: null));

        var cut = RenderPage(
            "/me/feedback?error=message&name=Margaret%20Atwood&email=margaret%40example.com&message=");

        Assert.Single(cut.FindAll(".mf-field.err"));
        Assert.NotNull(cut.Find("#mf-message-err"));
        Assert.Equal("Margaret Atwood", cut.Find("input[name=Name]").GetAttribute("value"));
        Assert.Equal("margaret@example.com", cut.Find("input[name=Email]").GetAttribute("value"));
    }

    private void WithAccount()
    {
        Services.AddSingleton<IStudentClient>(new FakeStudentClient("Margaret Atwood"));
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient(profile: null));
    }

    // Board FeedbackForm (#8303, DEC-328): the type first, «Помилка» ticked; the reply channel after the text.
    [Fact]
    public void Form_AsksTheTypeFirst_WithTheBugTicked_AndNoNotifyMeBox()
    {
        WithAccount();

        var cut = RenderPage("/me/feedback", email: "m@example.com");

        Assert.Equal(["Bug", "Complaint", "Idea"], cut.FindAll("input[name=kind]").Select(i => i.GetAttribute("value")));
        Assert.Equal("Bug", cut.Find("input[name=kind][checked]").GetAttribute("value"));
        Assert.Empty(cut.FindAll("input[name=notifyMe]"));
    }

    // Board FeedbackFormChat (D52-X28, DEC-425): a signed-in person is not asked where to answer — the line says the answer comes into their conversation, and the form posts no channel at all.
    [Fact]
    public void TheForm_AsksNoReplyChannel_AndSaysTheAnswerComesIntoTheConversation()
    {
        WithAccount();

        var cut = RenderPage("/me/feedback", email: "m@example.com");

        Assert.Empty(cut.FindAll("input[name=replyChannel]"));
        var line = cut.Find(".mf-reply").TextContent;
        Assert.Contains("The answer will come into the conversation", line, StringComparison.Ordinal);
        Assert.Contains("FlowOS Support", line, StringComparison.Ordinal);
        Assert.Contains("you can clarify there too", line, StringComparison.Ordinal);
        Assert.DoesNotContain("Telegram", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheNote_NoLongerOffersNoReply_ButStillPromisesTheTraceIdAndNothingElseOpened()
    {
        WithAccount();

        var note = RenderPage("/me/feedback").Find(".mf-note").TextContent;

        Assert.Contains("TraceId", note, StringComparison.Ordinal);
        Assert.DoesNotContain("«No reply»", note, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSentScreen_ForAConversationAnswer_SaysWhereTheAnswerComes()
    {
        WithAccount();

        var cut = RenderPage("/me/feedback?done=1&n=2041&ch=Conversation");

        Assert.Contains("We will answer in the «FlowOS Support» conversation", cut.Find(".mf-done-body").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void HandOver_AndTheContextLine_ExistOnlyWhenTheContextCameAsAParameter()
    {
        WithAccount();

        var bare = RenderPage("/me/feedback", email: "m@example.com");
        Assert.Empty(bare.FindAll("input[name=handOver]"));
        Assert.Empty(bare.FindAll(".mf-context"));

        var space = Guid.NewGuid();
        var withContext = RenderPage($"/me/feedback?screen=Pay&space={space}&spaceName=Yoga", email: "m@example.com");
        Assert.NotNull(withContext.Find("input[name=handOver]"));
        Assert.Equal(space.ToString(), withContext.Find("input[name=space]").GetAttribute("value"));
        Assert.Equal("Pay", withContext.Find("input[name=screen]").GetAttribute("value"));
        Assert.Contains("Pay", withContext.Find(".mf-context").TextContent);
        Assert.Contains("Yoga", withContext.Find(".mf-context").TextContent);
    }

    [Fact]
    public void SentScreen_ShowsTheNumberAndTheShortTraceId_AndTheSpaceRowOnlyWhenHandedOver()
    {
        WithAccount();

        var cut = RenderPage("/me/feedback?done=1&n=2041&ch=Email&trace=7f3a91c2d4e5f60718293a4b5c6d7e8f");

        var facts = cut.Find(".mf-facts").TextContent;
        Assert.Contains("F-2041", facts);
        Assert.Contains("7f3a-91c2", facts);
        Assert.Equal(2, cut.FindAll(".mf-fact").Count);

        var handed = RenderPage("/me/feedback?done=1&n=2041&ch=None&handed=1");
        Assert.Equal(2, handed.FindAll(".mf-fact").Count);
    }

    [Fact]
    public void SentScreen_NamesTheSpaceInTheSubtitle_OnlyWhenItGotTheText()
    {
        WithAccount();

        var handed = RenderPage("/me/feedback?done=1&n=7&ch=Email&handed=1&spaceName=%D0%99%D0%BE%D0%B3%D0%B0");
        Assert.Contains("Йога", handed.Find(".mf-done-body").TextContent);

        var plain = RenderPage("/me/feedback?done=1&n=7&ch=Email&spaceName=%D0%99%D0%BE%D0%B3%D0%B0");
        Assert.DoesNotContain("Йога", plain.Find(".mf-done-body").TextContent);
    }

    [Fact]
    public void SentScreen_HasTheLogoBesideBack_AndTheFormDoesNot()
    {
        WithAccount();

        Assert.Single(RenderPage("/me/feedback?done=1&n=7&ch=Email").FindAll(".mf-top .mf-logo"));
        Assert.Empty(RenderPage("/me/feedback").FindAll(".mf-logo"));
    }

    [Fact]
    public void SentScreen_DockKeyIsTheArrow()
    {
        WithAccount();

        RenderPage("/me/feedback?done=1&n=7&ch=Email");

        var key = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!);
        Assert.Equal("arrow-right", key.IconName);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(
        string relativeUrl, string? email = null, bool confirmed = true)
    {
        // Registered once: a test that renders twice cannot add a service after the first render.
        if (!_identitiesRegistered)
        {
            Services.AddSingleton(_identities);
            _identitiesRegistered = true;
        }
        NSubstitute.SubstituteExtensions.Returns(
            _identities.ReadAsync(_actorId, NSubstitute.Arg.Any<CancellationToken>()),
            new FlowOS.Web.Account.AccountIdentity(FlowOS.Modules.Platform.Domain.Identity.AccountKeyKind.Telegram, null, confirmed ? email : null, null));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost{relativeUrl}");

        var claims = new List<Claim> { new(FlowClaimTypes.PlatformActorId, _actorId.Value.ToString()) };
        if (email is not null) claims.Add(new Claim(ClaimTypes.Email, email));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MeFeedbackPage>());
    }

    private sealed class FakeStudentClient(string? displayName) : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(displayName is null
                ? null
                : new StudentProfileDto(Guid.NewGuid(), actorId.Value, displayName, "Active", [], false, null, DateTimeOffset.UtcNow));

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayNameArg, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayNameArg, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // Asserts the "wins over a second lookup" guard by failing loudly if OnInitializedAsync ever
    // calls this on an error round-trip.
    private sealed class ThrowingStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new InvalidOperationException("Should not resolve the profile on an error round-trip.");

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakePractitionerClient(string? profile) : IPractitionerClient
    {
        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(profile is null
                ? null
                : new PractitionerProfileDto(
                    Guid.NewGuid(), actorId.Value, profile, "practitioner", "Active",
                    [], [], null, null, DateTimeOffset.UtcNow));

        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task SetSlugAsync(PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsSlugAvailableAsync(PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(true);

        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId actorId, string? bio, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<FlowOS.BuildingBlocks.Domain.Contact.SocialNetwork, string?> links, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> ReorderGalleryAsync(PlatformActorId actorId, IReadOnlyList<string> itemRefs, CancellationToken cancellationToken) => throw new NotSupportedException();

        public IReadOnlyList<FlowOS.BuildingBlocks.Domain.Taxonomy.DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];
    }
}
