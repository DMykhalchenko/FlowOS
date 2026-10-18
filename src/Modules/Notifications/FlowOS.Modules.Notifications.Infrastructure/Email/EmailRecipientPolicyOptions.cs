// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Infrastructure.Email;

// #8027 / owner decision 2026-10-18 — who a stand may actually write to.
//
// Staging sends through the same relay and the same sender as production, so without this a staging notification
// can reach a real person (the Brevo transactional log cannot tell the two stands apart). OFF by default: production
// and every other host send to everybody, exactly as before. Staging switches it on in appsettings.Staging.json,
// and a test pins that production does not.
public sealed class EmailRecipientPolicyOptions
{
    public bool Enabled { get; set; }

    /// Whole domains that may receive a letter (matched exactly, case-insensitively: a subdomain or a look-alike is NOT allowed).
    public List<string> AllowedDomains { get; set; } = [];

    /// Single mailboxes that may receive a letter. The names of real people do not belong in the repository, so on a
    /// stand they come from the host's `.env` (see <see cref="AllowedAddressesCsv"/>).
    public List<string> AllowedAddresses { get; set; } = [];

    /// The same list as ONE value, comma-, semicolon- or whitespace-separated: a single environment variable
    /// (`Email__RecipientPolicy__AllowedAddressesCsv`) is what a host `.env` can carry without indexed keys.
    public string? AllowedAddressesCsv { get; set; }

    /// The SMTP host that takes every letter the policy holds back, where it can be inspected (a local catch-all such as Mailpit).
    /// Unset ⇒ the letter is logged and goes nowhere else.
    public string? SinkHost { get; set; }

    public int SinkPort { get; set; } = 1025;
}
