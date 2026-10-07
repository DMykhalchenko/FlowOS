// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7074 — VenuesPage read ?edit= once at mount, swallowed a failed load as an empty list, and left ?edit= in the URL
// after the sheet closed. Each case below was red before the fix.
public sealed class VenuesPageTests : FlowOSTestContext
{
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly IHostCalendarClient _client = Substitute.For<IHostCalendarClient>();
    private readonly RecordingLoggerProvider _log = new();

    public VenuesPageTests()
    {
        Services.AddSingleton(_client);
        Services.AddSingleton<ILoggerProvider>(_log);
    }

    private static HallView Hall(string name) => new(Guid.NewGuid(), name, 20, null, null);

    private IRenderedComponent<VenuesPage> RenderPage(bool withTenant = true)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "Host") };
        if (withTenant) claims.Add(new Claim(FlowClaimTypes.TenantIdSnakeCase, _tenant.ToString()));
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))));

        return Render<VenuesPage>(p => p.AddCascadingValue(authState));
    }

    [Fact]
    public void EditParameterChangingOnAMountedPage_OpensThatHallsSheet()
    {
        var hall = Hall("Terrace");
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([Hall("Annex"), hall]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ven-card").Count));
        Assert.Empty(cut.FindAll(".ven-sheet"));

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.InvokeAsync(() => nav.NavigateTo(nav.GetUriWithQueryParameter("edit", hall.Id)));

        cut.WaitForAssertion(() => Assert.Contains("Terrace", cut.Find("input.ven-input").GetAttribute("value")));
    }

    [Fact]
    public void ClosingTheSheet_DropsEditFromTheUrl()
    {
        var hall = Hall("Terrace");
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([hall]);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("edit", hall.Id));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ven-sheet")));
        Assert.Contains("edit=", nav.Uri);

        cut.Find(".fsh-scrim").Click();

        Assert.Empty(cut.FindAll(".ven-sheet"));
        Assert.DoesNotContain("edit=", nav.Uri);
    }

    [Fact]
    public void LoadFailure_ShowsRetry_LogsIt_AndDoesNotPretendTheListIsEmpty()
    {
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fer")));
        Assert.Empty(cut.FindAll(".ven-empty"));
        Assert.Contains(_log.Records, r => r.Exception?.Message == "boom");
    }

    [Fact]
    public void Retry_AfterAFailure_LoadsTheHalls()
    {
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IReadOnlyList<HallView>>(new InvalidOperationException("boom")),
                     Task.FromResult<IReadOnlyList<HallView>>([Hall("Annex")]));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fer")));

        cut.Find(".fer-retry").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ven-card")));
        Assert.Empty(cut.FindAll(".fer"));
    }

    [Fact]
    public void UndeterminedTenant_IsAnError_NotAnEmptyList()
    {
        var cut = RenderPage(withTenant: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fer")));
        Assert.Empty(cut.FindAll(".ven-empty"));
        _client.DidNotReceiveWithAnyArgs().GetHallsAsync(default, default);
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Records { get; } = [];

        public ILogger CreateLogger(string categoryName) => new Recorder(Records);

        public void Dispose() { }

        private sealed class Recorder(List<(LogLevel, string, Exception?)> records) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                records.Add((logLevel, formatter(state, exception), exception));
        }
    }
}
