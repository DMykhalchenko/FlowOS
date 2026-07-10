using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2329 — /practitioner/schedule kept as its own route (a genuinely distinct "every booking-open
// slot at every collaborating studio, any instructor" dataset), canon-fixed: adopts FlowCalendar
// (which embeds FlowSegmented for its own Week/Month toggle, superseding the old hand-rolled
// tri-state switcher and day/week/month grids), a page-owned retry panel for the collaborations
// load, and real studio names (sourced from CollaborationDto.TenantName, already batch-resolved by
// CollaborationClient.GetOwnCollaborationsAsync) instead of anonymised "Studio A/B" letters.
public sealed class SchedulePageTests : FlowOSTestContext
{
    private static readonly Guid TenantIdValue = Guid.NewGuid();
    private static readonly Guid CollaborationId = Guid.NewGuid();
    private static readonly Guid ProfileId = Guid.NewGuid();

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(
        FakeCollaborationClient collaborationClient, FakePractitionerScheduleClient scheduleClient)
    {
        Services.AddScoped<ICollaborationClient>(_ => collaborationClient);
        Services.AddScoped<IPractitionerScheduleClient>(_ => scheduleClient);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<SchedulePage>());
    }

    [Fact]
    public void Loaded_RendersRenamedTitle_AndFlowCalendar()
    {
        var collaborationClient = new FakeCollaborationClient(tenantName: "Sakura Yoga Studio");
        var scheduleClient = new FakePractitionerScheduleClient([MakeDay(MakeSlot("Morning Vinyasa"))]);

        var cut = RenderPage(collaborationClient, scheduleClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fcal-shell")));
        Assert.Equal("Studio schedule", cut.Find("h1.sc-title").TextContent);
    }

    [Fact]
    public void Loaded_ShowsRealStudioName_NotAnonymisedLetter()
    {
        var collaborationClient = new FakeCollaborationClient(tenantName: "Sakura Yoga Studio");
        var scheduleClient = new FakePractitionerScheduleClient([MakeDay(MakeSlot("Morning Vinyasa"))]);

        var cut = RenderPage(collaborationClient, scheduleClient);

        cut.WaitForAssertion(() => Assert.Contains("Sakura Yoga Studio", cut.Markup));
        Assert.DoesNotContain("Studio A", cut.Markup);
    }

    [Fact]
    public void NoActiveCollaborations_ShowsEmptyState()
    {
        var collaborationClient = new FakeCollaborationClient(hasActiveCollaboration: false);
        var scheduleClient = new FakePractitionerScheduleClient([]);

        var cut = RenderPage(collaborationClient, scheduleClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sc-empty-state")));
        Assert.Empty(cut.FindAll(".fcal-shell"));
    }

    [Fact]
    public void CollaborationLoadFails_ShowsRetryPanel_AndRetryRecovers()
    {
        var collaborationClient = new FakeCollaborationClient(
            tenantName: "Sakura Yoga Studio", failFirstCall: true);
        var scheduleClient = new FakePractitionerScheduleClient([MakeDay(MakeSlot("Morning Vinyasa"))]);

        var cut = RenderPage(collaborationClient, scheduleClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sc-retry")));
        Assert.Empty(cut.FindAll(".fcal-shell"));

        cut.Find(".sc-retry").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fcal-shell")));
        Assert.Empty(cut.FindAll(".sc-retry"));
    }

    private static PractitionerCalendarDayDto MakeDay(params PractitionerCalendarSlotDto[] slots) =>
        new(DateOnly.FromDateTime(DateTime.UtcNow), slots);

    private static PractitionerCalendarSlotDto MakeSlot(string title) => new(
        Guid.NewGuid(), title, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2),
        10, "BookingOpen", TenantIdValue);

    private sealed class FakeCollaborationClient(
        string tenantName = "", bool hasActiveCollaboration = true, bool failFirstCall = false)
        : ICollaborationClient
    {
        private bool _called;

        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        {
            if (failFirstCall && !_called)
            {
                _called = true;
                throw new InvalidOperationException("boom");
            }

            IReadOnlyList<CollaborationDto> result = hasActiveCollaboration
                ? [new CollaborationDto(CollaborationId, TenantIdValue, actorId.Value, ProfileId, "Active", PorukaGranted: false, TenantName: tenantName)]
                : [];
            return Task.FromResult(result);
        }

        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(!hasActiveCollaboration);

        public Task<CollaborationDto> InviteAsync(TenantId tenantId, PlatformActorId actorId, FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> AcceptAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> DeclineAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> WithdrawAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> PauseAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> ResumeAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> EndAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> GrantPorukaAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, bool isEmergingTalent, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakePractitionerScheduleClient(IReadOnlyList<PractitionerCalendarDayDto> days) : IPractitionerScheduleClient
    {
        public Task<IReadOnlyList<PractitionerCalendarDayDto>> GetCalendarAsync(
            IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult(days);

        public Task<IReadOnlyList<ScheduleSlotDto>> GetUnclaimedOpenSlotsAsync(
            TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ScheduleSlotDto> ClaimSlotAsync(
            TenantId tenantId, Guid slotId, PlatformActorId practitionerActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
