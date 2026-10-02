// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Booking;

/// <summary>
/// #6215 — splits the unauthenticated booking form's single "name" field into the
/// <c>FirstName</c>/<c>LastName</c> pair <see cref="FlowOS.Modules.CRM.Application.Commands
/// .ResolveOrCreateUnlinkedClientCommand"/> needs.
/// </summary>
/// <remarks>
/// A single word is a valid name (#6901): the field is labelled "Name", so it must accept one. The
/// unlinked-guest path creates its <c>Client</c> with <c>lastNameOptional: true</c>, so an empty
/// <paramref name="lastName"/> never reaches the <c>crm.client_name_required</c> guard.
/// </remarks>
internal static class PublicBookingGuestName
{
    public static bool TrySplit(string? fullName, out string firstName, out string lastName)
    {
        firstName = string.Empty;
        lastName = string.Empty;

        var trimmed = fullName?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            return false;

        var spaceIndex = trimmed.IndexOf(' ');
        if (spaceIndex < 0)
        {
            firstName = trimmed;
            return true;
        }

        firstName = trimmed[..spaceIndex].Trim();
        lastName = trimmed[(spaceIndex + 1)..].Trim();
        return true;
    }
}
