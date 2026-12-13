// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Relationships;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6779 — «Порадити» (canon: PractitionerDetail spec → «Порадити»). The key is a student's act and is offered only
// when every precondition the server would otherwise refuse is already met (keys = the guards); the step is in-body
// and the dock confirms; a refusal is a localized notice; and the recommender's own list never says «dismissed».
public sealed class PractitionerDetailRecommendationTests : FlowOSTestContext
{
    private static readonly Guid ViewerActorId = Guid.NewGuid();
    private static readonly Guid StudioId = Guid.NewGuid();

    private static PractitionerFeedItemDto Row(Guid actorId) => new(
        actorId, "Олена", AvatarRef: null, Disciplines: ["Hatha"], Element: "Wood",
        City: "Київ", Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow.AddDays(-30),
        SubLine: "Поки без занять", ProfileId: null, CollaborationStatus: null);

    private sealed class RecordingClient(RecommendationViewerState state, Exception? refuse = null) : ICollaborationRecommendationClient
    {
        public List<(RecommendationDirection Direction, TenantId Studio, string? Note)> Sent { get; } = [];

        public Task<RecommendationViewerState> GetViewerStateAsync(
            PlatformActorId viewer, PlatformActorId practitioner, CancellationToken cancellationToken)
            => Task.FromResult(state);

        public Task RecommendAsync(
            PlatformActorId recommender, RecommendationDirection direction, PlatformActorId practitioner,
            TenantId studio, string? note, CancellationToken cancellationToken)
        {
            if (refuse is not null)
                return Task.FromException(refuse);
            Sent.Add((direction, studio, note));
            return Task.CompletedTask;
        }

        public Task<RecipientRecommendation?> GetForRecipientAsync(
            CollaborationRecommendationId recommendationId, PlatformActorId viewer, CancellationToken cancellationToken)
            => Task.FromResult<RecipientRecommendation?>(null);

        public Task DismissAsync(
            CollaborationRecommendationId recommendationId, PlatformActorId viewer, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    private static RecommendationViewerState OneStudio() =>
        new([new RecommendableStudio(StudioId, "Тиша")], []);

    private static readonly Guid OtherStudioId = Guid.NewGuid();

    private static RecommendationViewerState TwoStudios() =>
        new([new RecommendableStudio(StudioId, "Тиша"), new RecommendableStudio(OtherStudioId, "Рух")], []);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderDetail(
        PractitionerFeedItemDto row, RecordingClient client, bool viewerIsStudent = true, bool following = true,
        Guid? viewer = null)
    {
        var follow = Substitute.For<IFollowClient>();
        follow.IsFollowingActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(following);
        Services.AddScoped(_ => follow);
        Services.AddScoped<ICollaborationRecommendationClient>(_ => client);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, (viewer ?? ViewerActorId).ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PractitionerDetail>(cp => cp
                .Add(c => c.Practitioner, row)
                .Add(c => c.ViewerIsStudent, viewerIsStudent)));
    }

    private IReadOnlyList<DockKey> Keys() => Services.GetRequiredService<ShellDockState>().Current!.Keys!;

    [Fact]
    public void StudentWhoFollowsBoth_IsOffered_Recommend_BesideInvite_AndNothingElse()
    {
        RenderDetail(Row(Guid.NewGuid()), new RecordingClient(OneStudio()));

        Assert.Equal(["Invite", "Recommend"], Keys().Where(k => k.Label != "Back" && !string.IsNullOrEmpty(k.Label)).Select(k => k.Label));
        Assert.Equal(DockKeyKind.Primary, Keys().Single(k => k.Label == "Recommend").Kind);
    }

    // D52-X63m: with «Шукаю» on, the request is the «Запропонувати» sheet with this teacher prefilled, not a form of the card's own.
    [Fact]
    public async Task WithSeekOn_TheRequestKey_OpensTheSheet_WithThisTeacher()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeek));
        var sheet = new ProposeSessionState();
        Services.AddSingleton(sheet);
        var teacher = Guid.NewGuid();
        var cut = RenderDetail(Row(teacher), new RecordingClient(OneStudio()));

        await cut.InvokeAsync(() => Keys().Single(k => k.Label == "Invite").OnClick.InvokeAsync());

        Assert.True(sheet.IsOpen);
        Assert.Equal(new ProposePrefill(new PlatformActorId(teacher)), sheet.Prefill);
        Assert.Empty(cut.FindAll(".prd-request"));
    }

    // #6887 — the key that unfollows wears the action (minus), never «check», which is the «subscribed» state mark.
    [Theory]
    [InlineData(true, "heart")]
    [InlineData(false, "heart")]
    public void FollowKey_IsTheHeart_NeverTheBell_InBothStates(bool following, string glyph)
    {
        var cut = RenderDetail(Row(Guid.NewGuid()), new RecordingClient(OneStudio()), following: following);

        var shown = cut.Find(".prd-follow svg").InnerHtml;
        Assert.Equal(Render<FlowIcon>(p => p.Add(c => c.Name, glyph).Add(c => c.Size, 18).Add(c => c.Decorative, true)).Find("svg").InnerHtml, shown);
        Assert.NotEqual(Render<FlowIcon>(p => p.Add(c => c.Name, "bell").Add(c => c.Size, 18).Add(c => c.Decorative, true)).Find("svg").InnerHtml, shown);
        Assert.NotEqual(Render<FlowIcon>(p => p.Add(c => c.Name, "plus").Add(c => c.Size, 18).Add(c => c.Decorative, true)).Find("svg").InnerHtml, shown);
    }

    [Fact]
    public void NonStudentFacet_IsNeverOffered_Recommend()
    {
        RenderDetail(Row(Guid.NewGuid()), new RecordingClient(OneStudio()), viewerIsStudent: false);

        Assert.DoesNotContain(Keys(), k => k.Label == "Recommend");
    }

    [Fact]
    public void ViewerWhoDoesNotFollowThePractitioner_IsNotOffered_Recommend()
    {
        RenderDetail(Row(Guid.NewGuid()), new RecordingClient(OneStudio()), following: false);

        Assert.DoesNotContain(Keys(), k => k.Label == "Recommend");
    }

    [Fact]
    public void ViewerWhoFollowsNoStudio_IsNotOffered_Recommend()
    {
        RenderDetail(Row(Guid.NewGuid()), new RecordingClient(RecommendationViewerState.Empty));

        Assert.DoesNotContain(Keys(), k => k.Label == "Recommend");
    }

    // The aggregate refuses recommender == practitioner (relationships.self_recommendation_forbidden), so the key that
    // could reach that refusal is not offered at all.
    [Fact]
    public void ViewingYourOwnRow_IsNotOffered_Recommend()
    {
        RenderDetail(Row(ViewerActorId), new RecordingClient(OneStudio()));

        Assert.DoesNotContain(Keys(), k => k.Label == "Recommend");
    }

    [Fact]
    public async Task PressingRecommend_RevealsTheStep_AndRelabelsTheSameKeyToSend_DisabledUntilAStudioIsChosen()
    {
        var cut = RenderDetail(Row(Guid.NewGuid()), new RecordingClient(TwoStudios()));

        await cut.InvokeAsync(() => Keys().Single(k => k.Label == "Recommend").OnClick.InvokeAsync());

        var send = Keys().Single(k => k.Kind == DockKeyKind.Primary);
        Assert.Equal("Send", send.Label);
        Assert.False(send.Enabled);
        Assert.DoesNotContain(Keys(), k => k.Label == "Invite");
        Assert.NotEmpty(cut.FindAll("input[name='recommend-note']"));
    }

    // The direction is preselected to the first value (spec): a picker with no radio checked reads as "choose one".
    [Fact]
    public async Task TheDirection_IsPreselected_ToStudioToPractitioner()
    {
        var cut = RenderDetail(Row(Guid.NewGuid()), new RecordingClient(TwoStudios()));
        await cut.InvokeAsync(() => Keys().Single(k => k.Label == "Recommend").OnClick.InvokeAsync());

        var direction = cut.FindAll(".prd-request .opt-chip").Take(2).ToList();

        Assert.Equal("true", direction[0].GetAttribute("aria-checked"));
        Assert.Equal("false", direction[1].GetAttribute("aria-checked"));
    }

    // One followed studio makes the picker a read-only fact; it must show that studio, not the placeholder, and the
    // key must already be live.
    [Fact]
    public async Task OneFollowedStudio_IsPreselected_AndSendIsAlreadyEnabled()
    {
        var cut = RenderDetail(Row(Guid.NewGuid()), new RecordingClient(OneStudio()));

        await cut.InvokeAsync(() => Keys().Single(k => k.Label == "Recommend").OnClick.InvokeAsync());

        Assert.Equal("Тиша", cut.Find(".prd-request .op-static-value").TextContent.Trim());
        Assert.True(Keys().Single(k => k.Kind == DockKeyKind.Primary).Enabled);
    }

    [Fact]
    public async Task Sending_CallsTheClientWithTheChosenDirectionStudioAndNote_ClosesTheStep_AndConfirms()
    {
        var client = new RecordingClient(TwoStudios());
        var cut = RenderDetail(Row(Guid.NewGuid()), client);
        await cut.InvokeAsync(() => Keys().Single(k => k.Label == "Recommend").OnClick.InvokeAsync());

        // The second radiogroup's chips are the studios; the first two are the direction.
        await cut.FindAll(".prd-request .opt-chip").Single(c => c.TextContent.Trim() == "Рух").ClickAsync(new());
        await cut.FindAll(".prd-request .opt-chip").Single(c => c.TextContent.Trim() == "This teacher — to a studio").ClickAsync(new());
        cut.Find("input[name='recommend-note']").Change("Great fit");
        await cut.InvokeAsync(() => Keys().Single(k => k.Kind == DockKeyKind.Primary && k.Label == "Send").OnClick.InvokeAsync());

        var sent = Assert.Single(client.Sent);
        Assert.Equal(RecommendationDirection.PractitionerToStudio, sent.Direction);
        Assert.Equal(new TenantId(OtherStudioId), sent.Studio);
        Assert.Equal("Great fit", sent.Note);
        Assert.Contains("Recommendation sent.", cut.Find(".flow-inline-message-success").TextContent);
        Assert.Empty(cut.FindAll("input[name='recommend-note']"));
        Assert.Contains(Keys(), k => k.Label == "Recommend");
    }

    // The words come from DomainErrorLocalizer — this sheet adds no branch that could tell the causes of
    // recommendation_unavailable apart, so a blocked retry and an unrelated refusal read identically.
    [Fact]
    public async Task ARefusal_ShowsTheLocalizedNotice_AndKeepsTheStepOpen()
    {
        var client = new RecordingClient(
            OneStudio(), new InvalidOperationException("relationships.recommendation_unavailable"));
        var cut = RenderDetail(Row(Guid.NewGuid()), client);
        await cut.InvokeAsync(() => Keys().Single(k => k.Label == "Recommend").OnClick.InvokeAsync());

        await cut.InvokeAsync(() => Keys().Single(k => k.Label == "Send").OnClick.InvokeAsync());

        Assert.Contains("The recommendation could not be sent.", cut.Find(".flow-inline-message-error").TextContent);
        Assert.Contains(Keys(), k => k.Label == "Send");
        Assert.NotEmpty(cut.FindAll("input[name='recommend-note']"));
    }

    [Fact]
    public void OwnRecommendations_AreListedWithTheStatusWordTheRecommenderMayKnow()
    {
        var sentAt = DateTimeOffset.UtcNow.AddDays(-2);
        var state = new RecommendationViewerState([], [
            new OwnRecommendationRow(RecommendationDirection.StudioToPractitioner, "Тиша", OwnRecommendationStatus.Sent, sentAt),
            new OwnRecommendationRow(RecommendationDirection.StudioToPractitioner, "Баланс", OwnRecommendationStatus.Lapsed, sentAt.AddDays(-30)),
            new OwnRecommendationRow(RecommendationDirection.PractitionerToStudio, "Рух", OwnRecommendationStatus.Collaborating, sentAt.AddDays(-10)),
        ]);

        var cut = RenderDetail(Row(Guid.NewGuid()), new RecordingClient(state));

        var rows = cut.FindAll(".prd-own-rec");
        Assert.Equal(3, rows.Count);
        Assert.Contains("Тиша", rows[0].TextContent);
        Assert.Contains("Sent ", rows[0].TextContent);
        Assert.Contains("Expired", rows[1].TextContent);
        Assert.Contains("Now collaborating", rows[2].TextContent);
        Assert.DoesNotContain("ismiss", cut.Markup);
    }

    [Fact]
    public void NoOwnRecommendations_MeansNoRegionAtAll()
    {
        var cut = RenderDetail(Row(Guid.NewGuid()), new RecordingClient(OneStudio()));

        Assert.Empty(cut.FindAll(".prd-own-recs"));
    }
}
