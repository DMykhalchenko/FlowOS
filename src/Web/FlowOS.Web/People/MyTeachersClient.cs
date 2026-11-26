// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.People;

// «Мої викладачі» (#7501, DEC-283) — the student's own view of who sees what. Keyed only by the acting person's
// PlatformActorId (PEOPLE-001): a teacher is a platform actor, a space is a tenant the person is a CRM client of.
public interface IMyTeachersClient
{
    Task<MyTeachersDto> GetAsync(PlatformActorId studentId, CancellationToken cancellationToken);

    // Show = null returns the channel to the student's global setting. Refused for a closed channel.
    Task SetDisclosureAsync(PlatformActorId studentId, PlatformActorId teacherId, TeacherContactDisclosureKind channel, bool? show, CancellationToken cancellationToken);

    // One-way (INV-REL-007): the edge row and the bookings stay, the contact and the right to write go.
    Task RemoveAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken);
}

// What the student sees of one teacher. The phone/email are the student's OWN account values, present only so the sheet
// can say which number the teacher can call; a channel the account lacks, or that the student does not share (DEC-391),
// has no value here and cannot be switched on from this sheet (an override only narrows).
public sealed record MyTeacherRowDto(
    PlatformActorId ActorId,
    string DisplayName,
    string? AvatarUrl,
    string? DisclosedPhone,
    string? DisclosedEmail,
    bool PhoneVisible,
    bool EmailVisible);

public sealed record MySpaceRowDto(Guid TenantId, string Name);

public sealed record MyTeachersDto(IReadOnlyList<MyTeacherRowDto> Teachers, IReadOnlyList<MySpaceRowDto> Spaces);

// SCOPE ISOLATION (ADR-0014, #2453) — every operation resolves its handlers from a fresh DI child scope.
public sealed class MyTeachersClient : IMyTeachersClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public MyTeachersClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<MyTeachersDto> GetAsync(PlatformActorId studentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var teacherIds = await sp.GetRequiredService<GetTeachersWithOpenChannelForStudentHandler>()
            .HandleAsync(new GetTeachersWithOpenChannelForStudentQuery(studentId), cancellationToken).ConfigureAwait(false);
        var profile = await sp.GetRequiredService<GetStudentProfileHandler>()
            .HandleAsync(new GetStudentProfileQuery(studentId), cancellationToken).ConfigureAwait(false);

        // The value is the account's own (DEC-391): AspNetUsers.Id is the platform actor id. A channel is shown only while the
        // student shares it, so «Безпека» is the single place that decides what a teacher can ever be shown.
        var account = await sp.GetRequiredService<UserManager<FlowOSUser>>()
            .FindByIdAsync(studentId.Value.ToString()).ConfigureAwait(false);
        var phone = profile is { ShareContactPhone: true } ? account?.PhoneNumber : null;
        var email = profile is { ShareContactEmail: true } ? account?.Email : null;

        var reads = sp.GetRequiredService<GetStudentContactForTeacherHandler>();
        var practitioners = sp.GetRequiredService<IPractitionerClient>();
        var faces = await sp.GetRequiredService<IPersonAvatarClient>()
            .GetManyAsync([.. teacherIds], cancellationToken).ConfigureAwait(false);

        var teachers = new List<MyTeacherRowDto>(teacherIds.Count);
        foreach (var teacher in teacherIds.DistinctBy(t => t.Value))
        {
            var visible = await reads.HandleAsync(new GetStudentContactForTeacherQuery(teacher, studentId), cancellationToken).ConfigureAwait(false);
            var name = (await practitioners.GetOwnProfileAsync(teacher, cancellationToken).ConfigureAwait(false))?.DisplayName ?? string.Empty;
            teachers.Add(new MyTeacherRowDto(
                teacher, name, MediaUrlOf(faces.GetValueOrDefault(teacher.Value)),
                phone, email,
                PhoneVisible: visible.Phone && phone is not null, EmailVisible: visible.Email && email is not null));
        }

        // A space is listed only where a CRM Client is linked to this person: a booking on a practitioner's own slot
        // creates the teacher's edge and no Client at the place's tenant (DEC-276), so a rented slot shows the teacher.
        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(studentId, cancellationToken).ConfigureAwait(false);
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var spaces = new List<MySpaceRowDto>();
        foreach (var tenantId in clients.Select(c => c.TenantId).Distinct())
        {
            var tenant = await tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
            if (tenant is not null)
                spaces.Add(new MySpaceRowDto(tenantId.Value, tenant.Name));
        }

        // #11449 — the repositories return no order: teachers by the name read on the row, spaces by theirs; a teacher with no profile name last.
        return new MyTeachersDto(
            [.. teachers.ByName(t => t.DisplayName, t => t.ActorId.Value)],
            [.. spaces.ByName(s => s.Name, s => s.TenantId)]);
    }

    public async Task SetDisclosureAsync(PlatformActorId studentId, PlatformActorId teacherId, TeacherContactDisclosureKind channel, bool? show, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetEdgeContactDisclosureHandler>()
            .HandleAsync(new SetEdgeContactDisclosureCommand(studentId, teacherId, channel, show), cancellationToken).ConfigureAwait(false);
    }

    public async Task RemoveAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RevokeRelationshipChannelHandler>()
            .HandleAsync(new RevokeRelationshipChannelCommand(studentId, teacherId), cancellationToken).ConfigureAwait(false);
    }

    private static string? MediaUrlOf(string? mediaRef) => string.IsNullOrEmpty(mediaRef) ? null : $"/media/{mediaRef}";
}
