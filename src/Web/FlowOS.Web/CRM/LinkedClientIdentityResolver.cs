// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;

namespace FlowOS.Web.CRM;

// #5017 — what ResolveOrCreateLinkedClientCommand needs to mint a NAMED, REACHABLE client on a first
// booking, instead of the email-derived stub CreateLinked used to be the only option for. One resolver
// for both booking entry points (public web, Telegram) so they read the same identity the same way —
// same rule FollowClient.ResolveDisplayNameAsync already established for a follower row: Student first
// (booking is a student-side action today), Practitioner as the fallback for an actor-books-a-class case.
//
// Takes the already-resolved FlowOSUser rather than a UserManager: both call sites already fetch it
// (email confirmation, phone-verification gate), and a second `FindByIdAsync` here would just repeat
// that lookup for no reason.
public static class LinkedClientIdentityResolver
{
    public static async Task<(string? DisplayName, string? Phone)> ResolveAsync(
        IStudentClient students,
        IPractitionerClient practitioners,
        FlowOSUser? user,
        PlatformActorId actorId,
        CancellationToken cancellationToken)
    {
        var student = await students.GetOwnProfileAsync(actorId, cancellationToken).ConfigureAwait(false);
        var displayName = student?.DisplayName;

        if (string.IsNullOrWhiteSpace(displayName))
        {
            var practitioner = await practitioners.GetOwnProfileAsync(actorId, cancellationToken).ConfigureAwait(false);
            displayName = practitioner?.DisplayName;
        }

        var phone = user is { PhoneNumberConfirmed: true } ? user.PhoneNumber : null;

        return (displayName, phone);
    }
}
