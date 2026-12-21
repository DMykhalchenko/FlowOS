// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Platform.Application.Tenants;

namespace FlowOS.Web.Integrations;

// Each operation resolves what it needs from a fresh child scope: the settings body shares its circuit with its siblings, and one circuit-scoped DbContext raced on is the #2453 hazard (ADR-0014).
public sealed class SpaceAlarmSourceClient(IServiceScopeFactory scopeFactory) : ISpaceAlarmSourceClient
{
    public async Task<SpaceAlarmSourceView?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var tenant = await services.GetRequiredService<ITenantRepository>().FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return null;

        var region = services.GetRequiredService<ICityReference>().TryResolveLocality(tenant.AddressLocality, out var city)
            ? AlarmRegions.OfCity(city.Slug)
            : null;
        var address = string.Join(", ", new[] { tenant.StreetAddress, tenant.AddressLocality }.Where(p => !string.IsNullOrWhiteSpace(p)));
        var mode = await services.GetRequiredService<GetSpaceAlarmSourceHandler>().HandleAsync(new GetSpaceAlarmSourceQuery(tenantId), cancellationToken).ConfigureAwait(false);

        var manual = await services.GetRequiredService<IAlarmStateReader>().ReadManualAsync(tenantId, cancellationToken).ConfigureAwait(false);

        return new SpaceAlarmSourceView(tenant.Name, region, address.Length == 0 ? null : address, mode, services.GetRequiredService<IAlarmSourceHealth>().Current, manual);
    }

    public async Task SetModeAsync(TenantId tenantId, SpaceAlarmSourceMode mode, string actor, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetSpaceAlarmSourceHandler>()
            .HandleAsync(new SetSpaceAlarmSourceCommand(tenantId, mode, actor), cancellationToken).ConfigureAwait(false);
    }

    public async Task AnnounceAsync(TenantId tenantId, bool active, PlatformActorId? actorId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var name = actorId is { } actor ? await NameOfAsync(services, actor, cancellationToken).ConfigureAwait(false) : string.Empty;

        await services.GetRequiredService<AnnounceSpaceAlarmHandler>()
            .HandleAsync(new AnnounceSpaceAlarmCommand(tenantId, active, name), cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> EndAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        // The item is addressed to the people who act for the space, and the press is checked against the same authority again: a stale row on another person's screen ends nothing.
        if (!await services.GetRequiredService<FlowOS.BuildingBlocks.Application.Platform.ISpaceAuthority>().IsOwnerOrAdminAsync(actorId, tenantId, cancellationToken).ConfigureAwait(false))
            return false;

        var name = await NameOfAsync(services, actorId, cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<EndSpaceAlarmHandler>().HandleAsync(new EndSpaceAlarmCommand(tenantId, name), cancellationToken).ConfigureAwait(false);

        // D52-T1 (#11005): the host ended it, and the closed row says so — «Тривогу завершено», not «Відбій надійшов». The alarm is ended FIRST: the sweeper opens the item again for a space still in an alarm, so closing
        // it before would bring it back. If the sweeper closes it in the moment between the two calls it reads as the all-clear, which is also true.
        await services.GetRequiredService<ResolveActionItemsHandler>().HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.AlarmUnended, ActionItemSubjectKind.Space, tenantId.Value, services.GetRequiredService<TimeProvider>().GetUtcNow(), ClosedBy: ActionItemClosedBy.Person),
            cancellationToken).ConfigureAwait(false);
        return true;
    }

    // A person's name is whichever profile they hold: the student's, then the teacher's (as the access list does).
    private static async Task<string> NameOfAsync(IServiceProvider services, PlatformActorId actor, CancellationToken cancellationToken)
    {
        var student = (await services.GetRequiredService<FlowOS.Web.Student.IStudentClient>().GetOwnProfileAsync(actor, cancellationToken).ConfigureAwait(false))?.DisplayName;
        if (!string.IsNullOrWhiteSpace(student))
            return student;

        var teacher = (await services.GetRequiredService<FlowOS.Web.Practitioner.IPractitionerClient>().GetOwnProfileAsync(actor, cancellationToken).ConfigureAwait(false))?.DisplayName;
        return string.IsNullOrWhiteSpace(teacher) ? string.Empty : teacher;
    }
}
