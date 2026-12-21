// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Access;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Access;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Access;

public sealed class SpaceAccessClient : ISpaceAccessClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SpaceAccessClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<SpaceAccessView> GetAsync(TenantId space, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var list = await sp.GetRequiredService<ListSpaceAccessHandler>()
            .HandleAsync(new ListSpaceAccessQuery(space, viewer), cancellationToken).ConfigureAwait(false);

        var actors = list.Members.Select(m => m.ActorId).Concat(list.ImplicitOwners).Distinct().ToList();
        var faces = await sp.GetRequiredService<IPersonAvatarClient>().GetManyAsync(actors, cancellationToken).ConfigureAwait(false);

        var people = new Dictionary<PlatformActorId, (string Name, string? Face)>();
        foreach (var actor in actors)
        {
            var name = await NameOfAsync(sp, actor, cancellationToken).ConfigureAwait(false);
            people[actor] = (name, faces.TryGetValue(actor.Value, out var face) ? $"/media/{face}" : null);
        }

        SpaceAccessPerson Person(PlatformActorId actor, SpaceRole role, SpaceMemberStatus status, DateTimeOffset? joined) =>
            new(actor, people[actor].Name, people[actor].Face, role, status, joined, actor == viewer);

        var owners = list.Members.Where(m => m.Role == SpaceRole.Owner)
            .Select(m => Person(m.ActorId, m.Role, m.Status, m.JoinedAtUtc))
            .Concat(list.ImplicitOwners.Select(a => Person(a, SpaceRole.Owner, SpaceMemberStatus.Active, null)))
            .ToList();
        var administrators = list.Members.Where(m => m.Role == SpaceRole.Administrator)
            .Select(m => Person(m.ActorId, m.Role, m.Status, m.JoinedAtUtc))
            .ToList();
        return new SpaceAccessView(owners, administrators, list.ViewerIsOwner);
    }

    public async Task<SpaceInvitationView?> GetInvitationAsync(TenantId space, PlatformActorId invitee, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var info = await sp.GetRequiredService<GetSpaceInvitationHandler>()
            .HandleAsync(new GetSpaceInvitationQuery(space, invitee), cancellationToken).ConfigureAwait(false);
        if (info is null)
            return null;

        var tenant = await sp.GetRequiredService<ITenantRepository>().FindAsync(space, cancellationToken).ConfigureAwait(false);
        var inviter = await NameOfAsync(sp, info.InvitedBy, cancellationToken).ConfigureAwait(false);
        return new SpaceInvitationView(tenant?.Name ?? string.Empty, inviter);
    }

    public Task<SpaceAccessResult> AcceptInvitationAsync(TenantId space, PlatformActorId invitee, CancellationToken cancellationToken)
        => RunAsync(sp => sp.GetRequiredService<AcceptSpaceInvitationHandler>()
            .HandleAsync(new AcceptSpaceInvitationCommand(space, invitee), cancellationToken));

    public Task<SpaceAccessResult> InviteAsync(TenantId space, PlatformActorId viewer, string email, CancellationToken cancellationToken)
        => RunAsync(sp => sp.GetRequiredService<InviteSpaceAdministratorHandler>()
            .HandleAsync(new InviteSpaceAdministratorCommand(space, viewer, email), cancellationToken));

    public Task<SpaceAccessResult> RemoveAsync(TenantId space, PlatformActorId viewer, PlatformActorId member, CancellationToken cancellationToken)
        => RunAsync(sp => sp.GetRequiredService<RemoveSpaceAdministratorHandler>()
            .HandleAsync(new RemoveSpaceAdministratorCommand(space, viewer, member), cancellationToken));

    private async Task<SpaceAccessResult> RunAsync(Func<IServiceProvider, Task> operation)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        try
        {
            await operation(scope.ServiceProvider).ConfigureAwait(false);
            return SpaceAccessResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return SpaceAccessResult.Fail(ex.Message);
        }
    }

    // A person's name is whichever profile they hold: the student's, then the teacher's.
    private static async Task<string> NameOfAsync(IServiceProvider sp, PlatformActorId actor, CancellationToken cancellationToken)
    {
        var student = (await sp.GetRequiredService<IStudentClient>().GetOwnProfileAsync(actor, cancellationToken).ConfigureAwait(false))?.DisplayName;
        if (!string.IsNullOrWhiteSpace(student))
            return student;

        var teacher = (await sp.GetRequiredService<IPractitionerClient>().GetOwnProfileAsync(actor, cancellationToken).ConfigureAwait(false))?.DisplayName;
        return string.IsNullOrWhiteSpace(teacher) ? string.Empty : teacher;
    }
}
