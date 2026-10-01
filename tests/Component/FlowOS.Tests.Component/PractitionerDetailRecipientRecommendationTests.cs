// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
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

// #6780 — direction B, the studio is told (canon: PractitionerDetail spec → «Порадити» → the recipient's side). The
// sheet shows a read-only «Рекомендація» region and a «Відхилити» key only while the recommendation the link named is
// Open, addressed to this viewer and about this very practitioner; every other case is the plain sheet.
public sealed class PractitionerDetailRecipientRecommendationTests : FlowOSTestContext
{
    private static readonly Guid HostActorId = Guid.NewGuid();
    private static readonly Guid PractitionerActorId = Guid.NewGuid();
    private static readonly TenantId Studio = TenantId.New();

    private static PractitionerFeedItemDto Row() => new(
        PractitionerActorId, "Олена", AvatarRef: null, Disciplines: ["Hatha"], Element: "Wood",
        City: "Київ", Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow.AddDays(-30),
        SubLine: "Поки без занять", ProfileId: Guid.NewGuid(), CollaborationStatus: null);

    private static RecipientRecommendation Recommendation(
        RecommendationDirection direction = RecommendationDirection.PractitionerToStudio,
        Guid? studioId = null, string? recommender = "Анна", string? note = "Чудова робота з групою", Guid? practitioner = null) => new(
        CollaborationRecommendationId.New(), direction, studioId ?? Studio.Value, "Тиша", recommender, note,
        new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero), practitioner ?? PractitionerActorId);

    private sealed class Client(RecipientRecommendation? found, Exception? refuseDismiss = null) : ICollaborationRecommendationClient
    {
        public List<CollaborationRecommendationId> Dismissed { get; } = [];
        public List<CollaborationRecommendationId> Asked { get; } = [];

        public Task<RecommendationViewerState> GetViewerStateAsync(
            PlatformActorId viewer, PlatformActorId practitioner, CancellationToken cancellationToken)
            => Task.FromResult(RecommendationViewerState.Empty);

        public Task RecommendAsync(
            PlatformActorId recommender, RecommendationDirection direction, PlatformActorId practitioner,
            TenantId studio, string? note, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<RecipientRecommendation?> GetForRecipientAsync(
            CollaborationRecommendationId recommendationId, PlatformActorId viewer, CancellationToken cancellationToken)
        {
            Asked.Add(recommendationId);
            return Task.FromResult(found);
        }

        public Task DismissAsync(
            CollaborationRecommendationId recommendationId, PlatformActorId viewer, CancellationToken cancellationToken)
        {
            if (refuseDismiss is not null)
                return Task.FromException(refuseDismiss);
            Dismissed.Add(recommendationId);
            return Task.CompletedTask;
        }
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderDetail(
        Client client, Guid? recommendationId, TenantId? studio = null)
    {
        Services.AddScoped<ICollaborationRecommendationClient>(_ => client);
        Services.AddScoped(_ => Substitute.For<IFollowClient>());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, HostActorId.ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PractitionerDetail>(cp => cp
                .Add(c => c.Practitioner, Row())
                .Add(c => c.StudioTenantId, studio ?? Studio)
                .Add(c => c.RecommendationId, recommendationId)));
    }

    private IReadOnlyList<DockKey> Keys() => Services.GetRequiredService<ShellDockState>().Current!.Keys!;

    [Fact]
    public void AnOpenRecommendation_ShowsTheRegion_WithRecommenderNoteAndDate_AndTheDismissKey()
    {
        var client = new Client(Recommendation());

        var cut = RenderDetail(client, Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".prd-recipient-rec")));
        Assert.Contains("Анна", cut.Find(".prd-recipient-rec-from").TextContent);
        Assert.Equal("Чудова робота з групою", cut.Find(".prd-recipient-rec-note").TextContent);
        Assert.Contains("1 October", cut.Find(".prd-recipient-rec-when").TextContent, StringComparison.OrdinalIgnoreCase);
        var dismiss = Assert.Single(Keys(), k => k.Label == "Dismiss");
        Assert.Equal(DockKeyKind.Default, dismiss.Kind);
        Assert.NotEqual(DockKeyKind.Danger, dismiss.Kind);
    }

    [Fact]
    public void ARecommenderWhoseNameNoLongerResolves_DropsTheNameInsteadOfPrintingAHole()
    {
        var cut = RenderDetail(new Client(Recommendation(recommender: null, note: null)), Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".prd-recipient-rec")));
        Assert.DoesNotContain("{0}", cut.Find(".prd-recipient-rec-from").TextContent);
        Assert.Empty(cut.FindAll(".prd-recipient-rec-note"));
    }

    [Fact]
    public void NoRecommendationInTheLink_IsThePlainSheet_WithNothingAsked()
    {
        var client = new Client(Recommendation());

        var cut = RenderDetail(client, recommendationId: null);

        cut.WaitForAssertion(() => Assert.NotNull(Keys()));
        Assert.Empty(client.Asked);
        Assert.Empty(cut.FindAll(".prd-recipient-rec"));
        Assert.DoesNotContain(Keys(), k => k.Label == "Dismiss");
    }

    [Fact]
    public void ARecommendationThatIsNotTheViewers_OrNotOpen_IsThePlainSheet_AndSaysNothingAboutWhy()
    {
        var cut = RenderDetail(new Client(found: null), Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.NotNull(Keys()));
        Assert.Empty(cut.FindAll(".prd-recipient-rec"));
        Assert.DoesNotContain(Keys(), k => k.Label == "Dismiss");
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Theory]
    [InlineData(RecommendationDirection.StudioToPractitioner)]
    public void ARecommendationOfTheOtherDirection_IsIgnoredByThisSheet(RecommendationDirection direction)
    {
        var cut = RenderDetail(new Client(Recommendation(direction)), Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.NotNull(Keys()));
        Assert.Empty(cut.FindAll(".prd-recipient-rec"));
        Assert.DoesNotContain(Keys(), k => k.Label == "Dismiss");
    }

    [Fact]
    public void ARecommendationAboutAnotherPractitioner_IsIgnored_OnThisSheet()
    {
        var cut = RenderDetail(new Client(Recommendation(practitioner: Guid.NewGuid())), Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.NotNull(Keys()));
        Assert.Empty(cut.FindAll(".prd-recipient-rec"));
        Assert.DoesNotContain(Keys(), k => k.Label == "Dismiss");
    }

    [Fact]
    public void ARecommendationForAnotherStudio_IsIgnored()
    {
        var cut = RenderDetail(new Client(Recommendation(studioId: Guid.NewGuid())), Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.NotNull(Keys()));
        Assert.Empty(cut.FindAll(".prd-recipient-rec"));
        Assert.DoesNotContain(Keys(), k => k.Label == "Dismiss");
    }

    [Fact]
    public async Task PressingDismiss_CallsTheCommandOnce_RemovesTheRegionAndTheKey_AndSaysSo()
    {
        var found = Recommendation();
        var client = new Client(found);
        var cut = RenderDetail(client, Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Single(Keys(), k => k.Label == "Dismiss"));

        await cut.InvokeAsync(() => Keys().Single(k => k.Label == "Dismiss").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(found.Id, Assert.Single(client.Dismissed)));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".prd-recipient-rec-from")));
        Assert.DoesNotContain(Keys(), k => k.Label == "Dismiss");
        Assert.Equal("Recommendation dismissed.", cut.Find(".prd-recipient-rec [role=status]").TextContent);
    }

    [Fact]
    public async Task ARefusedDismiss_AlsoRemovesTheRegion_AndShowsALocalizedNotice_NotTheRawCode()
    {
        var client = new Client(Recommendation(), new InvalidOperationException("relationships.recommendation_not_open"));
        var cut = RenderDetail(client, Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Single(Keys(), k => k.Label == "Dismiss"));

        await cut.InvokeAsync(() => Keys().Single(k => k.Label == "Dismiss").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".prd-recipient-rec [role=alert]")));
        Assert.DoesNotContain("relationships.", cut.Markup);
        Assert.DoesNotContain(Keys(), k => k.Label == "Dismiss");
    }
}
