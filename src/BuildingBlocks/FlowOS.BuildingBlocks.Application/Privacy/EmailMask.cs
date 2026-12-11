// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Privacy;

// D37-G3: an e-mail on an operator screen is the first letter and the domain — «n•••@gmail.com». Enough to recognise
// an address the operator already knows, never enough to write to the person. The same holds for a log line (#12621):
// every log that names a person's address writes it through here. In the shared kernel so every module can reach it.
public static class EmailMask
{
    private const string Hidden = "•••";

    public static string Mask(string email)
    {
        var at = email.LastIndexOf('@');
        return at < 1 ? Hidden : $"{email[0]}{Hidden}{email[at..]}";
    }
}
