// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Leasing;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4679 — the studio's half of #4646. The page had no test at all, which is how a duplicated placeholder
// survived review and a live walk-through: nothing here could have failed.
public sealed class ProposeHostLeasePageTests : FlowOSTestContext
{
    // The placeholder belongs to FlowSelect, which renders it as the native <select>'s empty-valued row.
    // Passing it in Options as well produced it TWICE — and the assertion is on the count of empty-valued
    // options rather than on the label, because a second copy is invisible in any screenshot and reads as
    // a normal select.
    [Fact]
    public void HallSelect_OffersExactlyOneEmptyValuedRow()
    {
        var cut = RenderPage(halls: [new HallView(Guid.NewGuid(), "Great hall", 12, null, null)]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#lease-hall option")));

        var options = cut.FindAll("#lease-hall option");
        Assert.Equal(1, options.Count(o => o.GetAttribute("value") is null or ""));
        Assert.Equal(2, options.Count);
    }

    // The desktop listbox iterates Options ONLY, so anything injected there is offered as a real answer —
    // and, while nothing is chosen, rendered with a checkmark as if it had been chosen. Real halls only.
    [Fact]
    public void DesktopListbox_ListsRealHallsOnly_NeverThePlaceholder()
    {
        var cut = RenderPage(halls: [new HallView(Guid.NewGuid(), "Great hall", 12, null, null)]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#lease-hall option")));

        // Whatever the trigger renders, the option SET is what the listbox draws from: one real hall.
        var listed = cut.FindAll("#lease-hall option")
            .Where(o => o.GetAttribute("value") is { Length: > 0 })
            .Select(o => o.TextContent.Trim())
            .ToList();

        Assert.Equal(["Great hall"], listed);
    }

    // The whole-venue lease is the reason the empty value exists at all (null HallId = every hall the
    // studio holds, AuthorisesAt). Removing the injected option must not remove the choice — FlowSelect
    // renders the placeholder whether or not Options is empty, which is what a studio with no halls needs.
    [Fact]
    public void AVenueWithNoHalls_StillOffersTheEmptyChoice()
    {
        var cut = RenderPage(halls: []);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#lease-hall option")));

        var options = cut.FindAll("#lease-hall option");
        Assert.Single(options);
        Assert.Equal(string.Empty, options[0].GetAttribute("value") ?? string.Empty);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(IReadOnlyList<HallView> halls)
    {
        Services.AddSingleton<IHostLeaseClient>(new StubHostLeaseClient());
        Services.AddSingleton<IHostCalendarClient>(new StubHostCalendarClient(halls));
        Services.AddSingleton(TimeProvider.System);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<ProposeHostLeasePage>());
    }

    private sealed class StubHostLeaseClient : IHostLeaseClient
    {
        public Task<IReadOnlyList<HostLeaseDto>> GetForGranteeAsync(
            PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostLeaseDto>>([]);

        public Task<IReadOnlyList<LeaseCandidate>> GetLeaseCandidatesAsync(
            TenantId studioTenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<LeaseCandidate>>([new LeaseCandidate(Guid.NewGuid(), "Андрій")]);

        public Task ProposeAsync(
            TenantId studioTenantId, PlatformActorId granteeActorId, Guid? hallId,
            DateTimeOffset effectiveFromUtc, DateTimeOffset effectiveToUtc, long rateKopecks,
            CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<HostLeaseDto> AcceptAsync(
            TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<HostLeaseDto> DeclineAsync(
            TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<HostLeaseDto>> GetForStudioAsync(
            TenantId studioTenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostLeaseDto>>([]);

        public Task<HostLeaseDto> WithdrawAsync(
            TenantId studioTenantId, HostLeaseId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<HostLeaseDto> EndAsync(
            TenantId studioTenantId, HostLeaseId id, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class StubHostCalendarClient(IReadOnlyList<HallView> halls) : IHostCalendarClient
    {
        public Task<IReadOnlyList<HallView>> GetHallsAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(halls);

        public Task<HostCalendarDay> GetCalendarAsync(Guid tenantId, DateOnly date, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Guid> CreateHallAsync(
            Guid tenantId, string name, int capacity, string? equipment, string? photoUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task UpdateHallAsync(
            Guid tenantId, Guid hallId, string name, int capacity, string? equipment, string? photoUrl,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task DeleteHallAsync(Guid tenantId, Guid hallId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string> UploadHallPhotoAsync(
            Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
