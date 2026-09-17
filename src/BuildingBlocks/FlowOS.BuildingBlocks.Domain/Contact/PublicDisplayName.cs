// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.BuildingBlocks.Domain.Contact;

// #5806 — a value shaped like an email address is contact data, not a name (#5737's own reasoning for
// PractitionerProfile), and it can reach a public or cross-actor surface two ways: a row written before
// a write-side guard existed, or a door with no guard at all (StudentProfile had none until this same
// change). Both need the identical shape check, at the READ boundary this time — a write-side refusal
// cannot repair a row already in the database. Shared here rather than left as a fourth copy of the
// regex (PractitionerProfile, AccountEndpoints, and the practitioner error-code comment each already
// carried their own), which is exactly how this stayed a gap for StudentProfile in the first place.
public static class PublicDisplayName
{
    private static readonly Regex EmailShapedPattern = new(@"^\S+@\S+\.\S+$", RegexOptions.Compiled);

    public static bool LooksLikeEmail(string value) => EmailShapedPattern.IsMatch(value);

    // Falls back to the address's local part rather than a stock placeholder or hiding the row
    // outright: a name is still more useful than nothing, and the local part alone is not the
    // contact address. Matches what a sibling surface already showed for the same account (#5806).
    public static string Sanitize(string value)
        => LooksLikeEmail(value) ? value[..value.IndexOf('@')] : value;
}
