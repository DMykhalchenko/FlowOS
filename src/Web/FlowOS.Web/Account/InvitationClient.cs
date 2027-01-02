// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Web.Localization;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Relationships;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Account;

// The acceptance of every kind of invitation for a signed-in person: the site's key (InvitationEndpoints) and the first-party API (#14077) spend a link the same way.
public sealed class InvitationClient(IServiceScopeFactory scopes) : IInvitationClient
{
    public async Task<InvitationLanding> ReadAsync(string token, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<InvitationLandingResolver>().ResolveAsync(token, cancellationToken);
    }

    public async Task<InvitationLanding> AcceptAsync(string token, PlatformActorId person, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var landing = await services.GetRequiredService<InvitationLandingResolver>().ResolveAsync(token, cancellationToken);
        if (landing.State != InvitationState.Pending)
            return landing;

        var users = services.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await users.FindByIdAsync(person.Value.ToString()) ?? throw new InvalidOperationException(DomainErrorCodes.Relationships.InvitationNotFound);
        switch (landing.Kind)
        {
            case InvitationKind.Teacher:
                // #6666 — the register path activates the Student facet before accepting (#6652); an account
                // that reaches this line signed in may hold none (a teacher-only or legacy account), and the
                // edge would otherwise open for a person with no StudentProfile. Idempotent.
                // #12190 — the person's name or a confirmed address, never the key; with neither, «Без імені».
                var displayName = AccountIdentity.Of(user, displayName: null).DoorName ?? services.GetRequiredService<IStringLocalizer<SharedResource>>()["Account.Unnamed"];
                await AccountEndpoints.ProvisionStudentForNewUserAsync(user, displayName, users, services.GetRequiredService<RoleManager<FlowOSRole>>(), services.GetRequiredService<ActivateStudentFacetHandler>(), cancellationToken);
                await services.GetRequiredService<ITeacherStudentInvitationClient>().AcceptAsync(token, person, cancellationToken);
                break;
            case InvitationKind.Instructor:
                await services.GetRequiredService<IInstructorInvitationClient>().AcceptAsync(token, person, cancellationToken);
                break;
            default:
                var phone = user is { PhoneNumberConfirmed: true } ? user.PhoneNumber : null;
                await services.GetRequiredService<AcceptClientInvitationHandler>().HandleAsync(new AcceptClientInvitationCommand(token, person, phone), cancellationToken);
                break;
        }

        return landing with { State = InvitationState.Accepted, ByThisPress = true };
    }
}
