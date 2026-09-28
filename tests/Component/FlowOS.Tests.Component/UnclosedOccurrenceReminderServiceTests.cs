// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics.Metrics;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Attendance;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5807 — on staging, restarts happen more often than this worker's 1h interval, and RunOnStart => false
// meant every restart pushed its first tick another hour out: an occurrence already past its 24h grace
// stayed unescalated for hours after each redeploy. This pins the fix at the one place it is externally
// observable — the worker must tick on host start, not wait a full interval — so a future edit that
// reintroduces RunOnStart => false (e.g. copy-pasting OccurrenceTimeoutService's own reasoning, which is
// deliberately still false — see that class) fails loudly instead of silently regressing on staging again.
public sealed class UnclosedOccurrenceReminderServiceTests
{
    [Fact]
    public async Task TheWorkerTicksOnHostStartRatherThanWaitingAFullInterval()
    {
        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.FindOpenPastGraceAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([]);

        var services = new ServiceCollection()
            .AddScoped(_ => occurrences)
            .AddScoped(_ => Substitute.For<IScheduleSlotRepository>())
            .AddScoped(_ => Substitute.For<IStudioInstructorRepository>())
            .AddScoped(_ => Substitute.For<ITenantHostResolver>())
            .AddScoped<BookingHostRecipientResolver>()
            .AddScoped(_ => Substitute.For<INotificationRepository>())
            .AddScoped(_ => Substitute.For<INotificationPreferenceRepository>())
            .AddScoped(_ => Substitute.For<IPlatformNotificationPreferenceRepository>())
            .AddScoped(_ => Substitute.For<IQuietHoursRepository>())
            .AddScoped(_ => Substitute.For<IDigestPreferenceRepository>())
            .AddScoped(_ => Substitute.For<ITenantNotificationDefaultsRepository>())
            .AddScoped(_ => TimeProvider.System)
            .AddScoped<RequestNotificationHandler>()
            .AddScoped(_ => NullLogger<UnclosedOccurrenceReminderSweeper>.Instance)
            .AddScoped<UnclosedOccurrenceReminderSweeper>()
            .BuildServiceProvider();

        // A 10-minute interval the test never waits out — if RunOnStart regresses to false, the tick
        // this test asserts on would not arrive until that interval elapsed, and the test would time out
        // rather than pass on a stale heartbeat.
        var interval = TimeSpan.FromMinutes(10);
        var registration = new WorkerHeartbeatRegistration(
            typeof(UnclosedOccurrenceReminderService),
            "attendance-unclosed-occurrence-reminder",
            interval,
            WorkerHeartbeatServiceCollectionExtensions.StalenessThresholdFor(
                interval, WorkerHeartbeatServiceCollectionExtensions.DefaultStalenessFactor));

        var registry = new WorkerHeartbeatRegistry(
            TimeProvider.System,
            new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>());

        var worker = new UnclosedOccurrenceReminderService(
            new WorkerHeartbeatContext(registry, [registration]),
            services.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            NullLogger<UnclosedOccurrenceReminderService>.Instance);

        await ((IHostedService)worker).StartAsync(CancellationToken.None);
        try
        {
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            while (registry.Get("attendance-unclosed-occurrence-reminder")!.TotalTicks == 0 && DateTime.UtcNow < deadline)
                await Task.Delay(10);

            Assert.True(
                registry.Get("attendance-unclosed-occurrence-reminder")!.TotalTicks > 0,
                "Expected the worker to tick on host start; it never did within 5s on a 10-minute interval.");
        }
        finally
        {
            await ((IHostedService)worker).StopAsync(CancellationToken.None);
        }
    }
}
