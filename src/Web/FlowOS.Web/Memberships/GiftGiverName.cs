// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Memberships;

/// <summary>
/// D52-X39c (#11551) — whose name heads a gift: the buyer's, only when it is a name. A phone-registered account is named by its number until the name gate is passed, and anyone with the link reads this page,
/// so a number, a masked number and an e-mail address are all withheld.
/// </summary>
public static class GiftGiverName
{
    // A number written with words beside it («тел. 050 123 45 67») is still a number.
    private const int PhoneShapedDigits = 7;

    public static string? Presentable(string? displayName)
    {
        var name = displayName?.Trim();
        if (string.IsNullOrEmpty(name) || name.Contains('@') || !name.Any(char.IsLetter) || name.Count(char.IsDigit) >= PhoneShapedDigits)
            return null;

        return name;
    }
}
