// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

// ADR-0014: every operation resolves its handler/repository from a fresh DI child scope.
public sealed class ClassDefaultsClient : IClassDefaultsClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ClassDefaultsClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<ClassDefaults> GetForTeacherAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var profile = await scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>()
            .FindByActorAsync(actorId, cancellationToken).ConfigureAwait(false);
        return profile is null ? ClassDefaults.None : new ClassDefaults(profile.DefaultClassFormat, profile.DefaultMeetingLink);
    }

    public async Task<int> GetLowAttendanceHoursAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<ITenantRepository>()
            .FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return tenant?.LowAttendanceWarningHours ?? Tenant.DefaultLowAttendanceWarningHours;
    }

    public async Task<ClassDefaults> GetForStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<ITenantRepository>()
            .FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return ClassDefaults.None;

        MinBookingsRule? rule = tenant is { DefaultMinBookings: { } count, DefaultMinBookingsHoursBefore: { } hours }
            ? new MinBookingsRule(count, hours)
            : null;
        return new ClassDefaults(tenant.DefaultClassFormat, tenant.DefaultMeetingLink, rule, tenant.LowAttendanceWarningHours, tenant.DefaultRemindBelow);
    }

    public async Task SetForTeacherAsync(PlatformActorId actorId, ClassDefaults defaults, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetPractitionerClassDefaultsHandler>()
            .HandleAsync(new SetPractitionerClassDefaultsCommand(actorId, defaults.Format, defaults.MeetingLink), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SetForStudioAsync(TenantId tenantId, ClassDefaults defaults, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetTenantClassDefaultsHandler>()
            .HandleAsync(new SetTenantClassDefaultsCommand(tenantId, defaults.Format, defaults.MeetingLink), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SetLowAttendanceRuleForStudioAsync(TenantId tenantId, MinBookingsRule? cancel, int? remindBelow, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetTenantMinBookingsDefaultHandler>()
            .HandleAsync(new SetTenantMinBookingsDefaultCommand(tenantId, cancel?.MinBookings, cancel?.HoursBefore, remindBelow), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SetLowAttendanceHoursForStudioAsync(TenantId tenantId, int hours, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetTenantLowAttendanceHoursHandler>()
            .HandleAsync(new SetTenantLowAttendanceHoursCommand(tenantId, hours), cancellationToken)
            .ConfigureAwait(false);
    }
}
