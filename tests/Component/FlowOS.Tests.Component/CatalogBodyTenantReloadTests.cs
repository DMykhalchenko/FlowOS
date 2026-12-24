// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Memberships;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7074 — the catalogue bodies loaded once in OnInitializedAsync: a Tenant that arrived or changed afterwards was
// ignored, and a load failure was swallowed without a log. Checked across the bodies that share the shape:
// MembershipPlans, Instructors (ContentPages keeps the same code and is covered by its own page tests).
public sealed class CatalogBodyTenantReloadTests : FlowOSTestContext
{
    private readonly TenantId _first = TenantId.New();
    private readonly TenantId _second = TenantId.New();
    private readonly RecordingProvider _log = new();

    public CatalogBodyTenantReloadTests() => Services.AddSingleton<ILoggerProvider>(_log);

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
