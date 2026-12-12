// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Identity;

// D42-C4 / DEC-336: the two texts an SMS may carry — a code and the link of a paid guest booking. No names and no sums.
public static class SmsTemplates
{
    // The second line is the one-time-code autofill form (`@domain #code`): a phone offers the code only when the domain
    // equals the domain the person signs in at, so the caller passes THE sign-in domain, never a guess. Without a
    // domain (none configured) the line is left out rather than written with a wrong one.
    public static string Code(string code, string? signInDomain) =>
        string.IsNullOrWhiteSpace(signInDomain)
            ? $"FlowOS: код {code}. Нікому не кажіть."
            : $"FlowOS: код {code}. Нікому не кажіть.\n@{signInDomain.Trim()} #{code}";

    // The link of a booking a guest has paid for, to open it. The link carries the whole of what the text would
    // otherwise have to say, so the text names nothing.
    public static string PaidBookingLink(string url) =>
        $"FlowOS: ваш запис оплачено. Відкрити: {url}";
}
