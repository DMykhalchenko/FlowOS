using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #5655 — CollaborationRequestDetail: the PRACTITIONER's sheet for a request they sent and nobody has
// answered. One key, «Скасувати пропозицію» (StudioCollaboration.Withdraw takes no argument). Accept and
// Decline are absent by design — only the studio answers a request (DEC-129).
public sealed class CollaborationRequestDetailTests : FlowOSTestContext
{
    [Fact]
    [UkCulture]
    public void RendersStateContext_AndStudioFocus_WithTheSentDate()
    {
        var cut = RenderDetail(new FakeCollaborationClient());

        // The SAME strings the row states — read out of CollaborationRequestFormatter on both surfaces,
        // so the cell and the sheet one tap apart cannot say one fact in two languages.
        // #6726 — the state is the sheet's one badge (capitalized: it stands alone), the send date a labelled fact.
        Assert.Equal("Очікує відповіді", Assert.Single(cut.FindAll(".crd-badge")).TextContent.Trim());
        Assert.Contains("crd-badge--wait", cut.Find(".crd-badge").ClassList);
        Assert.Equal("Синтез", cut.Find(".crd-hero-title").TextContent.Trim());
        Assert.Empty(cut.FindAll(".crd-hero-ctx"));
        Assert.Empty(cut.FindAll(".crd-hero-sub"));
        Assert.Equal("Надіслано", cut.Find(".crd-row-tx").TextContent.Trim());
        Assert.False(string.IsNullOrWhiteSpace(cut.Find(".crd-row-rt").TextContent));
    }

    [Fact]
    public void OffersWithdrawOnly_NeverAcceptOrDecline()
    {
        var cut = RenderDetail(new FakeCollaborationClient());
        var dock = Services.GetRequiredService<ShellDockState>();

        var keys = dock.Current!.Keys!;
        Assert.Equal(2, keys.Count);
        Assert.Contains(keys, k => k.IconName == "back-arrow");
        var action = Assert.Single(keys, k => k.Kind == DockKeyKind.Primary);
        Assert.Equal("Withdraw proposal", action.Label);
        Assert.True(action.Enabled);
        _ = cut;
    }

    [Fact]
    public async Task WithdrawKey_OnSuccess_CallsWithdraw_AndRaisesOnResolvedWithTheReadBackRow()
    {
        CollaborationDto? resolved = null;
        var client = new FakeCollaborationClient();
        var cut = RenderDetail(client, onResolved: c => resolved = c);

        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.True(client.WithdrawCalled);
        // The state the store reports, never one the sheet inferred from "the call did not throw".
        Assert.Equal("Withdrawn", resolved?.Status);
    }

    [Fact]
    public async Task RefusedTransition_ShowsTheDomainReason_AndReEnablesTheDock()
    {
        var client = new FakeCollaborationClient(refusal: "practitioner.collaboration_not_invited");
        var cut = RenderDetail(client);
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        Assert.Single(cut.FindAll(".flow-inline-message-error"));
        Assert.True(Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).Enabled);
    }

    [Fact]
    [UkCulture]
    public void UnresolvedStudioName_FallsBackToALabel_NeverAGuid()
    {
        var cut = RenderDetail(new FakeCollaborationClient(), Item(tenantName: null));

        var title = cut.Find(".crd-hero-title").TextContent.Trim();
        Assert.Equal("Простір", title);
    }

    private IRenderedComponent<CollaborationRequestDetail> RenderDetail(
        FakeCollaborationClient client, CollaborationRequestFeedItem? item = null, Action<CollaborationDto>? onResolved = null)
    {
        Services.AddScoped<ICollaborationClient>(_ => client);
        Services.AddSingleton(Studio);

        return Render<CollaborationRequestDetail>(p => p
            .Add(c => c.Request, item ?? Item())
            .Add(c => c.OnResolved, (CollaborationDto c) => onResolved?.Invoke(c)));
    }

    private static readonly StudioTime Studio = new(new ConfigurationBuilder().Build());

    private static CollaborationRequestFeedItem Item(string? tenantName = "Синтез") =>
        new(new CollaborationDto(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            nameof(CollaborationStatus.Invited), PorukaGranted: false,
            TenantName: tenantName, TenantSlug: "syntez",
            InitiatedBy: CollaborationPartyRole.Practitioner,
            InvitedAt: DateTimeOffset.UtcNow.AddDays(-2)), Studio);

    private sealed class FakeCollaborationClient(string? refusal = null) : ICollaborationClient
    {
        public bool WithdrawCalled { get; private set; }

        public Task<CollaborationDto> WithdrawAsync(CollaborationId id, CollaborationParty withdrawnBy, CancellationToken cancellationToken)
        {
            WithdrawCalled = true;

            if (refusal is not null)
                throw new InvalidOperationException(refusal);

            return Task.FromResult(new CollaborationDto(
                id.Value, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                nameof(CollaborationStatus.Withdrawn), PorukaGranted: false,
                TenantName: "Синтез", TenantSlug: "syntez",
                InitiatedBy: CollaborationPartyRole.Practitioner,
                InvitedAt: DateTimeOffset.UtcNow.AddDays(-2)));
        }

        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> InviteAsync(
            TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CollaborationParty invitedBy,
            CancellationToken cancellationToken, Guid? targetStudioInstructorId = null)
            => throw new NotSupportedException();

        public Task<CollaborationDto> AcceptAsync(CollaborationId id, CollaborationParty acceptedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> DeclineAsync(CollaborationId id, CollaborationParty declinedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> PauseAsync(CollaborationId id, CollaborationParty pausedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> ResumeAsync(CollaborationId id, CollaborationParty resumedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> EndAsync(CollaborationId id, string reasonCode, CollaborationParty endedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> GrantPorukaAsync(
            CollaborationId id, bool isEmergingTalent, CollaborationParty grantedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
