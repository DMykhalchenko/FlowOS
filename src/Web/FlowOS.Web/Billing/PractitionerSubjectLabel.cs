// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Platform;

namespace FlowOS.Web.Billing;

/// <summary>
/// How a practitioner's platform subscription is named to the operator: the account's email, else the teacher's
/// profile name, and null only when the account is gone, which the page reads as «видалений суб'єкт» (#12039).
/// </summary>
/// <remarks>
/// A phone-only account (DEC-156) has no email, and an email-only label read such a teacher as deleted, which also
/// hid the row's «Деталі». An erased account keeps its row as a tombstone (DEC-303), so it is asked for by liveness,
/// not by presence, or an erased teacher's surviving profile name would reappear on the ledger.
/// </remarks>
internal static class PractitionerSubjectLabel
{
    public static async Task<string?> ResolveAsync(
        IActorAddressResolver accounts, IPractitionerProfileRepository profiles, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var account = await accounts.FindLiveAccountAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (account is null)
            return null;

        if (account.Email is not null)
            return account.Email;

        var profile = await profiles.FindByActorAsync(actorId, cancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(profile?.DisplayName) ? null : profile.DisplayName;
    }
}
