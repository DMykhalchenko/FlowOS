// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

// #6957 / DEC-165 — the default class format and room link, per owner: the teacher for a venue-less class,
// the studio for its own. The link is a secret of the same class as a slot's, so this is a Web-only read
// for the owner's settings and the create form — it is on no DTO, event or public surface.
public sealed record ClassDefaults(ClassFormat? Format, string? MeetingLink)
{
    public static ClassDefaults None { get; } = new(null, null);
}

public interface IClassDefaultsClient
{
    Task<ClassDefaults> GetForTeacherAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task<ClassDefaults> GetForStudioAsync(TenantId tenantId, CancellationToken cancellationToken);

    // Pro-gated on a change INTO an Online format or a link: refuses with platform.pro_required.
    Task SetForTeacherAsync(PlatformActorId actorId, ClassDefaults defaults, CancellationToken cancellationToken);

    Task SetForStudioAsync(TenantId tenantId, ClassDefaults defaults, CancellationToken cancellationToken);
}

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

    public async Task<ClassDefaults> GetForStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<ITenantRepository>()
            .FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return tenant is null ? ClassDefaults.None : new ClassDefaults(tenant.DefaultClassFormat, tenant.DefaultMeetingLink);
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
}
