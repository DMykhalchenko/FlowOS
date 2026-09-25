// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Booking;

/// <summary>
/// #6215 — splits the unauthenticated booking form's single "name" field into the
/// <c>FirstName</c>/<c>LastName</c> pair <see cref="FlowOS.Modules.CRM.Application.Commands
/// .ResolveOrCreateUnlinkedClientCommand"/> needs.
/// </summary>
/// <remarks>
/// Deliberately stricter than <c>Client.CreateLinked</c>'s own inline split (which tolerates an empty
/// <c>LastName</c>): the CHECKBOX-OFF branch calls <c>Client.Create</c>, whose domain guard throws
/// <c>crm.client_name_required</c> on either half being blank, so a single-word name would fail AFTER
/// the phone is already verified — the worst place to lose a visitor. Validating both halves here, before
/// the OTP is even sent, means the guard is never reached by this caller.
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
            return false;

        var first = trimmed[..spaceIndex].Trim();
        var last = trimmed[(spaceIndex + 1)..].Trim();
        if (first.Length == 0 || last.Length == 0)
            return false;

        firstName = first;
        lastName = last;
        return true;
    }
}
