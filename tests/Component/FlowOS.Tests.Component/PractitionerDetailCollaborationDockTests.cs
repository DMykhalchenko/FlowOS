// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6420 — the host's PractitionerDetail dock is gated on CollaborationStatus, and (per the family's
// "keys = the guards" law, DetailSheet/spec.md's PractitionerDetail row) on InitiatedBy/PausedBy too —
// a key that the aggregate would refuse must never be offered (the #2520 shape).
public sealed class PractitionerDetailCollaborationDockTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = TenantId.New();

    private static PractitionerFeedItemDto Row(
        string? collaborationStatus,
        CollaborationPartyRole initiatedBy = CollaborationPartyRole.Unknown,
        CollaborationPartyRole pausedBy = CollaborationPartyRole.Unknown,
        Guid? profileId = null) => new(
            Guid.NewGuid(), "Олена", AvatarRef: null, Disciplines: ["Hatha"], Element: "Wood",
            City: "Київ", Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow.AddDays(-30),
            SubLine: "Поки без занять",
            ProfileId: profileId ?? Guid.NewGuid(),
            CollaborationStatus: collaborationStatus,
            CollaborationId: collaborationStatus is null ? null : Guid.NewGuid(),
            CollaborationInitiatedBy: initiatedBy,
            CollaborationPausedBy: pausedBy,
            StandingLabel: collaborationStatus is null ? null : $"Standing:{collaborationStatus}");

    [Fact]
    public void NoStanding_OffersInvite()
    {
        Render<PractitionerDetail>(p => p
            .Add(c => c.Practitioner, Row(collaborationStatus: null))
            .Add(c => c.StudioTenantId, Tenant));

        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        Assert.Equal("add", key.IconName);
        Assert.True(key.Enabled);
    }

    [Fact]
    public void Invited_StudioInitiated_OffersWithdraw_NotADisabledLabel()
    {
        Render<PractitionerDetail>(p => p
            .Add(c => c.Practitioner, Row(nameof(CollaborationStatus.Invited), initiatedBy: CollaborationPartyRole.Studio))
            .Add(c => c.StudioTenantId, Tenant));

        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        Assert.Equal("cancel", key.IconName);
        Assert.True(key.Enabled);
    }

    // The practitioner sent this one (#4785, find-space) — Withdraw belongs to the SENDER
    // (studio_collaboration.not_the_initiator), so the studio sees the standing, disabled, exactly as
    // it did before this row could be gated on InitiatedBy at all.
    [Fact]
    public void Invited_PractitionerInitiated_OffersDisabledStandingLabel_NeverWithdraw()
    {
        Render<PractitionerDetail>(p => p
            .Add(c => c.Practitioner, Row(nameof(CollaborationStatus.Invited), initiatedBy: CollaborationPartyRole.Practitioner))
            .Add(c => c.StudioTenantId, Tenant));

        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        Assert.Equal("check", key.IconName);
        Assert.False(key.Enabled);
    }

    [Fact]
    public void Active_OffersPauseAndEnd()
    {
        Render<PractitionerDetail>(p => p
            .Add(c => c.Practitioner, Row(nameof(CollaborationStatus.Active)))
            .Add(c => c.StudioTenantId, Tenant));

        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;
        Assert.Contains(keys, k => k.IconName == "pause_circle" && k.Enabled);
        Assert.Contains(keys, k => k.IconName == "cancel" && k.Kind == DockKeyKind.Danger);
    }

    [Fact]
    public void Paused_StudioPaused_OffersResumeAndEnd()
    {
        Render<PractitionerDetail>(p => p
            .Add(c => c.Practitioner, Row(nameof(CollaborationStatus.Paused), pausedBy: CollaborationPartyRole.Studio))
            .Add(c => c.StudioTenantId, Tenant));

        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;
        Assert.Contains(keys, k => k.IconName == "refresh" && k.Enabled);
        Assert.Contains(keys, k => k.IconName == "cancel" && k.Kind == DockKeyKind.Danger);
    }

    // Resume belongs to the side that paused it (studio_collaboration.not_the_pausing_party, DEC-129
    // point 3) — the practitioner paused this one, so the studio gets End only, never Resume.
    [Fact]
    public void Paused_PractitionerPaused_OffersOnlyEnd_NeverResume()
    {
        Render<PractitionerDetail>(p => p
            .Add(c => c.Practitioner, Row(nameof(CollaborationStatus.Paused), pausedBy: CollaborationPartyRole.Practitioner))
            .Add(c => c.StudioTenantId, Tenant));

        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;
        Assert.DoesNotContain(keys, k => k.IconName == "refresh");
        Assert.Contains(keys, k => k.IconName == "cancel" && k.Kind == DockKeyKind.Danger);
    }

    [Theory]
    [InlineData(nameof(CollaborationStatus.Declined))]
    [InlineData(nameof(CollaborationStatus.Withdrawn))]
    [InlineData(nameof(CollaborationStatus.Ended))]
    public void TerminalStatus_OffersInviteAgain(string status)
    {
        Render<PractitionerDetail>(p => p
            .Add(c => c.Practitioner, Row(status))
            .Add(c => c.StudioTenantId, Tenant));

        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        Assert.Equal("add", key.IconName);
        Assert.True(key.Enabled);
    }

    [Fact]
    public async Task WithdrawKey_Click_CallsWithdraw_AndRaisesOnCollaborationChangedWithTheReadBackRow()
    {
        var client = new RecordingCollaborationClient();
        Services.AddScoped<ICollaborationClient>(_ => client);
        CollaborationDto? received = null;

        var cut = Render<PractitionerDetail>(p => p
            .Add(c => c.Practitioner, Row(nameof(CollaborationStatus.Invited), initiatedBy: CollaborationPartyRole.Studio))
            .Add(c => c.StudioTenantId, Tenant)
            .Add(c => c.OnCollaborationChanged, (CollaborationDto d) => received = d));

        var key = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.True(client.WithdrawCalled);
        Assert.Equal(nameof(CollaborationStatus.Withdrawn), received?.Status);
    }

    // Завершити follows BookingDetail's in-body reason shape (spec.md → "Relationship"): the key
    // relabels to the confirm shape and stays disabled until a reason is picked, never a second sheet.
    [Fact]
    public async Task EndKey_RevealsReasonPicker_StaysDisabledUntilChosen_ThenCallsEndWithTheReason()
    {
        var client = new RecordingCollaborationClient();
        Services.AddScoped<ICollaborationClient>(_ => client);

        var cut = Render<PractitionerDetail>(p => p
            .Add(c => c.Practitioner, Row(nameof(CollaborationStatus.Active)))
            .Add(c => c.StudioTenantId, Tenant));

        var dock = Services.GetRequiredService<ShellDockState>();
        var endKey = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Danger);
        await cut.InvokeAsync(() => endKey.OnClick.InvokeAsync());

        var confirmKey = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Danger);
        Assert.False(confirmKey.Enabled);
        Assert.NotEmpty(cut.FindComponents<OptionPicker<string>>());

        var picker = cut.FindComponent<OptionPicker<string>>();
        await cut.InvokeAsync(() => picker.Instance.ValueChanged.InvokeAsync(StudioCollaborationEndReasons.NoLongerTeaching));

        confirmKey = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Danger);
        Assert.True(confirmKey.Enabled);

        await cut.InvokeAsync(() => confirmKey.OnClick.InvokeAsync());

        Assert.True(client.EndCalled);
        Assert.Equal(StudioCollaborationEndReasons.NoLongerTeaching, client.CapturedEndReason);
    }

    private sealed class RecordingCollaborationClient : ICollaborationClient
    {
        public bool WithdrawCalled { get; private set; }
        public bool PauseCalled { get; private set; }
        public bool ResumeCalled { get; private set; }
        public bool EndCalled { get; private set; }
        public string? CapturedEndReason { get; private set; }

        public Task<CollaborationDto> InviteAsync(
            TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CollaborationParty invitedBy,
            CancellationToken cancellationToken, Guid? targetStudioInstructorId = null)
            => Task.FromResult(Dto(nameof(CollaborationStatus.Invited)));

        public Task<CollaborationDto> WithdrawAsync(CollaborationId id, CollaborationParty withdrawnBy, CancellationToken cancellationToken)
        {
            WithdrawCalled = true;
            return Task.FromResult(Dto(nameof(CollaborationStatus.Withdrawn)));
        }

        public Task<CollaborationDto> PauseAsync(CollaborationId id, CollaborationParty pausedBy, CancellationToken cancellationToken)
        {
            PauseCalled = true;
            return Task.FromResult(Dto(nameof(CollaborationStatus.Paused)));
        }

        public Task<CollaborationDto> ResumeAsync(CollaborationId id, CollaborationParty resumedBy, CancellationToken cancellationToken)
        {
            ResumeCalled = true;
            return Task.FromResult(Dto(nameof(CollaborationStatus.Active)));
        }

        public Task<CollaborationDto> EndAsync(CollaborationId id, string reasonCode, CollaborationParty endedBy, CancellationToken cancellationToken)
        {
            EndCalled = true;
            CapturedEndReason = reasonCode;
            return Task.FromResult(Dto(nameof(CollaborationStatus.Ended)));
        }

        private static CollaborationDto Dto(string status) => new(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), status, PorukaGranted: false);

        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> AcceptAsync(CollaborationId id, CollaborationParty acceptedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> DeclineAsync(CollaborationId id, CollaborationParty declinedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> GrantPorukaAsync(
            CollaborationId id, bool isEmergingTalent, CollaborationParty grantedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
