// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Relationships;

namespace FlowOS.Web.Account;

// The three token spaces are disjoint, so they are asked in turn and the first that knows the token answers (#6652,
// #7437, #2168). Shared by the page that shows the invitation and the endpoint that accepts it, so the two cannot
// disagree about which space a token is in.
public sealed class InvitationLandingResolver
{
    private readonly ITeacherStudentInvitationClient _teacherInvitations;
    private readonly IInstructorInvitationClient _instructorInvitations;
    private readonly GetInvitationByTokenQuery _studioInvitations;
    private readonly ITenantRepository _tenants;

    public InvitationLandingResolver(
        ITeacherStudentInvitationClient teacherInvitations,
        IInstructorInvitationClient instructorInvitations,
        GetInvitationByTokenQuery studioInvitations,
        ITenantRepository tenants)
    {
        _teacherInvitations = teacherInvitations;
        _instructorInvitations = instructorInvitations;
        _studioInvitations = studioInvitations;
        _tenants = tenants;
    }

    public async Task<InvitationLanding> ResolveAsync(string token, CancellationToken cancellationToken)
    {
        var teacher = await _teacherInvitations.PreviewAsync(token, cancellationToken);
        if (teacher.State != TeacherInvitationPreviewState.NotFound)
        {
            var state = teacher.State switch
            {
                TeacherInvitationPreviewState.Expired => InvitationState.Expired,
                TeacherInvitationPreviewState.Revoked => InvitationState.Revoked,
                TeacherInvitationPreviewState.Accepted => InvitationState.Accepted,
                _ => InvitationState.Pending,
            };
            return new InvitationLanding(InvitationKind.Teacher, state, teacher.TeacherName, teacher.InviteeName, teacher.ExpiresAt);
        }

        var instructor = await _instructorInvitations.PreviewAsync(token, cancellationToken);
        if (instructor.State != InstructorInvitationPreviewState.NotFound)
        {
            var state = instructor.State switch
            {
                InstructorInvitationPreviewState.Expired => InvitationState.Expired,
                InstructorInvitationPreviewState.Revoked => InvitationState.Revoked,
                InstructorInvitationPreviewState.Accepted => InvitationState.Accepted,
                _ => InvitationState.Pending,
            };
            var studio = instructor.TenantId is { } tenantId ? await _tenants.FindAsync(tenantId, cancellationToken) : null;
            return new InvitationLanding(InvitationKind.Instructor, state, studio?.Name ?? string.Empty, instructor.InviteeName, instructor.ExpiresAt);
        }

        var preview = await _studioInvitations.HandleAsync(token, cancellationToken);
        if (preview is null)
            return InvitationLanding.NotFound;

        var studioState = preview.Reason switch
        {
            "crm.invitation_expired" => InvitationState.Expired,
            "crm.invitation_already_accepted" => InvitationState.Accepted,
            _ => InvitationState.Pending,
        };
        var tenant = await _tenants.FindAsync(preview.TenantId, cancellationToken);
        return new InvitationLanding(InvitationKind.Studio, studioState, tenant?.Name ?? string.Empty, preview.FirstName, preview.ExpiresAt);
    }
}
