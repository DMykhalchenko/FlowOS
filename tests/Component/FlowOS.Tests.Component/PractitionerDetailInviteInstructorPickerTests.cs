// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4468 — split out of #4456: the mechanism that links a host-designated placeholder StudioInstructor
// row on collaboration accept was already in place; nothing set the id. This is the picker that sets it.
public sealed class PractitionerDetailInviteInstructorPickerTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = TenantId.New();

    private static PractitionerFeedItemDto Row(Guid? profileId, bool alreadyEngaged = false) => new(
        Guid.NewGuid(), "Олена", AvatarRef: null, Disciplines: ["Hatha"], Element: "Wood",
        City: "Київ", Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow.AddDays(-30),
        SubLine: "Поки без занять", ProfileId: profileId,
        CollaborationStatus: alreadyEngaged ? "Active" : null);

    private sealed class FakeInstructors : IStudioInstructorClient
    {
        private readonly IReadOnlyList<StudioInstructorDto> _roster;
        public FakeInstructors(IReadOnlyList<StudioInstructorDto> roster) => _roster = roster;

        public Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, string? avatarUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<FlowOS.Modules.Scheduling.Application.Queries.StudioLeaderDto>> GetLeadersAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<StudioInstructorDto> CreateWithPhoneAsync(TenantId tenantId, string displayName, string? phone, CancellationToken ct) => throw new NotSupportedException();
        public Task UpdateAsync(TenantId tenantId, Guid instructorId, string displayName, string? phone, CancellationToken ct) => throw new NotSupportedException();
        public Task SetShowOnPublicPageAsync(TenantId tenantId, Guid instructorId, bool show, CancellationToken ct) => throw new NotSupportedException();
        public Task ArchiveAsync(TenantId tenantId, Guid instructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> ReplaceFutureClassesAsync(TenantId tenantId, Guid fromInstructorId, Guid toInstructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructorDto>> GetInstructorsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(_roster);

        public Task<string> UploadInstructorAvatarAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task DeleteAsync(TenantId tenantId, Guid instructorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class CapturingCollaborationClient : ICollaborationClient
    {
        public Guid? CapturedTargetStudioInstructorId { get; private set; }
        public bool Invited { get; private set; }

        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<bool> IsIndependentAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(true);

        public Task<CollaborationDto> InviteAsync(
            TenantId tenantId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId,
            FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty invitedBy, CancellationToken cancellationToken,
            Guid? targetStudioInstructorId = null)
        {
            Invited = true;
            CapturedTargetStudioInstructorId = targetStudioInstructorId;
            return Task.FromResult(new CollaborationDto(
                Guid.NewGuid(), tenantId.Value, actorId.Value, profileId.Value, "Invited", false));
        }

        public Task<CollaborationDto> AcceptAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty acceptedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> DeclineAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty declinedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> WithdrawAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty withdrawnBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> PauseAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty pausedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> ResumeAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty resumedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<CollaborationDto> EndAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, string reasonCode, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty endedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> GrantPorukaAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, bool isEmergingTalent, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty grantedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    [Fact]
    public void RosterHasAnUnlinkedPlaceholder_PickerIsShown()
    {
        var profileId = Guid.NewGuid();
        var instructor = new StudioInstructorDto(Guid.NewGuid(), "Ірина Коваль", LinkedActorId: null);
        Services.AddScoped<IStudioInstructorClient>(_ => new FakeInstructors([instructor]));

        var cut = Render<PractitionerDetail>(p => p
            .Add(c => c.Practitioner, Row(profileId))
            .Add(c => c.StudioTenantId, Tenant));

        // Exactly 1 unlinked instructor resolves OptionPicker's Auto mode to Static — a fact ("Is this
        // someone already on your schedule?") with a "Change" promotion link, not a control — so the
        // name itself surfaces only once promoted to Inline (TS-001, #5848).
        var opField = cut.FindAll(".op-label")
            .First(l => l.TextContent.Contains("Is this someone already on your schedule?")).ParentElement!;
        opField.QuerySelector(".op-static-link")!.Click();

        Assert.Contains("Ірина Коваль", cut.Markup);
    }

    [Fact]
    public void RosterHasNoUnlinkedPlaceholder_PickerIsSkippedEntirely()
    {
        var profileId = Guid.NewGuid();
        var linked = new StudioInstructorDto(Guid.NewGuid(), "Вже пов'язана", LinkedActorId: Guid.NewGuid());
        Services.AddScoped<IStudioInstructorClient>(_ => new FakeInstructors([linked]));

        var cut = Render<PractitionerDetail>(p => p
            .Add(c => c.Practitioner, Row(profileId))
            .Add(c => c.StudioTenantId, Tenant));

        // OptionPicker's Name is reserved for future EditContext wiring and never reaches the DOM (its
        // own spec), so the absence check is on the field's own label instead.
        Assert.DoesNotContain("Is this someone already on your schedule?", cut.Markup);
    }

    [Fact]
    public async Task DesignatingAPlaceholder_ThreadsItsIdIntoTheInvite()
    {
        var profileId = Guid.NewGuid();
        var instructorId = Guid.NewGuid();
        var instructor = new StudioInstructorDto(instructorId, "Ірина Коваль", LinkedActorId: null);
        Services.AddScoped<IStudioInstructorClient>(_ => new FakeInstructors([instructor]));

        var collaborations = new CapturingCollaborationClient();
        Services.AddScoped<ICollaborationClient>(_ => collaborations);

        var cut = Render<PractitionerDetail>(p => p
            .Add(c => c.Practitioner, Row(profileId))
            .Add(c => c.StudioTenantId, Tenant));

        var picker = cut.FindComponent<OptionPicker<string>>();
        await cut.InvokeAsync(() => picker.Instance.ValueChanged.InvokeAsync(instructorId.ToString()));

        var dock = Services.GetRequiredService<ShellDockState>();
        var inviteKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "add");
        await cut.InvokeAsync(() => inviteKey.OnClick.InvokeAsync());

        Assert.True(collaborations.Invited);
        Assert.Equal(instructorId, collaborations.CapturedTargetStudioInstructorId);
    }

    [Fact]
    public async Task SkippingThePicker_LeavesTheTargetNull()
    {
        var profileId = Guid.NewGuid();
        var instructor = new StudioInstructorDto(Guid.NewGuid(), "Ірина Коваль", LinkedActorId: null);
        Services.AddScoped<IStudioInstructorClient>(_ => new FakeInstructors([instructor]));

        var collaborations = new CapturingCollaborationClient();
        Services.AddScoped<ICollaborationClient>(_ => collaborations);

        var cut = Render<PractitionerDetail>(p => p
            .Add(c => c.Practitioner, Row(profileId))
            .Add(c => c.StudioTenantId, Tenant));

        var dock = Services.GetRequiredService<ShellDockState>();
        var inviteKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "add");
        await cut.InvokeAsync(() => inviteKey.OnClick.InvokeAsync());

        Assert.True(collaborations.Invited);
        Assert.Null(collaborations.CapturedTargetStudioInstructorId);
    }
}
