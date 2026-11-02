// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Identity;

// D37-G3: an e-mail on an operator screen is the first letter and the domain — «n•••@gmail.com». Enough to recognise
// an address the operator already knows, never enough to write to the person.
public static class EmailMask
{
    private const string Hidden = "•••";

    public static string Mask(string email)
    {
        var at = email.LastIndexOf('@');
        return at < 1 ? Hidden : $"{email[0]}{Hidden}{email[at..]}";
    }
}
