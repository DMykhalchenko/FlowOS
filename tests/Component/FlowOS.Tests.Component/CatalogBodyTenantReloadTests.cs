// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Memberships;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7074 — the catalogue bodies loaded once in OnInitializedAsync: a Tenant that arrived or changed afterwards was
// ignored, and a load failure was swallowed without a log. Checked across the bodies that share the shape:
// Rooms, MembershipPlans, Instructors (ContentPages keeps the same code and is covered by its own page tests).
public sealed class CatalogBodyTenantReloadTests : FlowOSTestContext
{
    private readonly TenantId _first = TenantId.New();
    private readonly TenantId _second = TenantId.New();
    private readonly RecordingProvider _log = new();

    public CatalogBodyTenantReloadTests() => Services.AddSingleton<ILoggerProvider>(_log);

    [Fact]
    public void Rooms_ReloadWhenTheTenantArrivesLate_AndWhenItChanges()
    {
        var client = Substitute.For<IHostCalendarClient>();
        Services.AddSingleton(client);
        client.GetHallsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<HallView>());

        var cut = Render<RoomsSettingsBody>();
        client.DidNotReceiveWithAnyArgs().GetHallsAsync(default, default);

        cut.Render(p => p.Add(c => c.Tenant, _first));
        cut.WaitForAssertion(() => client.Received(1).GetHallsAsync(_first.Value, Arg.Any<CancellationToken>()));

        cut.Render(p => p.Add(c => c.Tenant, _second));
        cut.WaitForAssertion(() => client.Received(1).GetHallsAsync(_second.Value, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void Rooms_ASlowResponseForTheOldTenant_NeverOverwritesTheNewOne()
    {
        var client = Substitute.For<IHostCalendarClient>();
        Services.AddSingleton(client);
        var slow = new TaskCompletionSource<IReadOnlyList<HallView>>();
        client.GetHallsAsync(_first.Value, Arg.Any<CancellationToken>()).Returns(slow.Task);
        client.GetHallsAsync(_second.Value, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<HallView>>([new HallView(Guid.NewGuid(), "New tenant hall", 10, null, null)]));

        var cut = Render<RoomsSettingsBody>(p => p.Add(c => c.Tenant, _first));
        cut.Render(p => p.Add(c => c.Tenant, _second));
        cut.WaitForAssertion(() => Assert.Contains("New tenant hall", cut.Markup));

        slow.SetResult([new HallView(Guid.NewGuid(), "Old tenant hall", 10, null, null)]);

        cut.WaitForAssertion(() => Assert.DoesNotContain("Old tenant hall", cut.Markup));
        Assert.Contains("New tenant hall", cut.Markup);
    }

    [Fact]
    public void Rooms_ARerenderWithTheSameTenant_DoesNotRefetch()
    {
        var client = Substitute.For<IHostCalendarClient>();
        Services.AddSingleton(client);
        client.GetHallsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<HallView>());

        var cut = Render<RoomsSettingsBody>(p => p.Add(c => c.Tenant, _first));
        cut.WaitForAssertion(() => client.Received(1).GetHallsAsync(_first.Value, Arg.Any<CancellationToken>()));

        cut.Render(p => p.Add(c => c.Tenant, _first));

        client.Received(1).GetHallsAsync(_first.Value, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Rooms_LoadFailure_IsLogged()
    {
        var client = Substitute.For<IHostCalendarClient>();
        Services.AddSingleton(client);
        client.GetHallsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));

        var cut = Render<RoomsSettingsBody>(p => p.Add(c => c.Tenant, _first));

        cut.WaitForAssertion(() => Assert.Contains("Could not load rooms", cut.Markup));
        Assert.Contains(_log.Exceptions, e => e.Message == "boom");
    }

    [Fact]
    public void MembershipPlans_ReloadWhenTheTenantArrivesLate_AndLogAFailure()
    {
        var client = Substitute.For<IMembershipAdminClient>();
        Services.AddSingleton(client);
        client.GetPlansAsync(_first, false, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));
        client.GetPlansAsync(_second, false, Arg.Any<CancellationToken>()).Returns(Array.Empty<MembershipPlanDto>());

        var cut = Render<MembershipPlansSettingsBody>();
        client.DidNotReceiveWithAnyArgs().GetPlansAsync(default, default, default);

        cut.Render(p => p.Add(c => c.Tenant, _first));
        cut.WaitForAssertion(() => Assert.Contains(_log.Exceptions, e => e.Message == "boom"));

        cut.Render(p => p.Add(c => c.Tenant, _second));
        cut.WaitForAssertion(() => client.Received(1).GetPlansAsync(_second, false, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void Instructors_ReloadWhenTheTenantArrivesLate_AndLogAFailure()
    {
        var client = Substitute.For<IStudioInstructorClient>();
        Services.AddSingleton(client);
        Services.AddSingleton(Substitute.For<FlowOS.Web.Practitioner.IInstructorInvitationClient>());
        client.GetLeadersAsync(_first, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));
        client.GetLeadersAsync(_second, Arg.Any<CancellationToken>()).Returns(Array.Empty<StudioLeaderDto>());

        var cut = Render<InstructorsSettingsBody>();
        client.DidNotReceiveWithAnyArgs().GetLeadersAsync(default, default);

        cut.Render(p => p.Add(c => c.Tenant, _first));
        cut.WaitForAssertion(() => Assert.Contains(_log.Exceptions, e => e.Message == "boom"));

        cut.Render(p => p.Add(c => c.Tenant, _second));
        cut.WaitForAssertion(() => client.Received(1).GetLeadersAsync(_second, Arg.Any<CancellationToken>()));
    }

    private sealed class RecordingProvider : ILoggerProvider
    {
        public List<Exception> Exceptions { get; } = [];

        public ILogger CreateLogger(string categoryName) => new Recorder(Exceptions);

        public void Dispose() { }

        private sealed class Recorder(List<Exception> exceptions) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (exception is not null) exceptions.Add(exception);
            }
        }
    }
}
