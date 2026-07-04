using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class HostCalendarPageTests : FlowOSTestContext
{
    private readonly FakeHostCalendarClient _client = new();

    public HostCalendarPageTests()
    {
        Services.AddSingleton<IHostCalendarClient>(_client);
    }

    [Fact]
    public void ZeroLanes_RendersFilledAssistEmptyState_NotABareLine()
    {
        // #2024 — the empty day previously rendered a single bare <p>, no title/structure.
        var tenantId = Guid.NewGuid();
        _client.Day = new HostCalendarDay(DateOnly.FromDateTime(DateTime.Today), [], []);

        var cut = RenderPage(tenantId);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".flow-state-panel")));
        var panel = cut.Find(".flow-state-panel");
        Assert.NotEmpty(panel.QuerySelectorAll("h2"));
        Assert.NotEmpty(panel.QuerySelectorAll("p"));
    }

    [Fact]
    public void NonZeroLanes_RendersLanes_NotTheEmptyState()
    {
        var tenantId = Guid.NewGuid();
        _client.Day = new HostCalendarDay(
            DateOnly.FromDateTime(DateTime.Today),
            [new HostCalendarLane(Guid.NewGuid(), "Main hall", [])],
            []);

        var cut = RenderPage(tenantId);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".hcal-lane")));
        Assert.Empty(cut.FindAll(".flow-state-panel"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid tenantId)
    {
        var authState = Task.FromResult(new AuthenticationState(BuildUser(tenantId)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<HostCalendarPage>());
    }

    private static ClaimsPrincipal BuildUser(Guid tenantId) =>
        new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Teacher"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));

    private sealed class FakeHostCalendarClient : IHostCalendarClient
    {
        public HostCalendarDay Day { get; set; } = new(DateOnly.FromDateTime(DateTime.Today), [], []);

        public Task<HostCalendarDay> GetCalendarAsync(Guid tenantId, DateOnly date, CancellationToken cancellationToken)
            => Task.FromResult(Day);

        public Task<IReadOnlyList<HallView>> GetHallsAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HallView>>([]);

        public Task<Guid> CreateHallAsync(Guid tenantId, string name, int capacity, string? equipment, string? photoUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task UpdateHallAsync(Guid tenantId, Guid hallId, string name, int capacity, string? equipment, string? photoUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task DeleteHallAsync(Guid tenantId, Guid hallId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string> UploadHallPhotoAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
