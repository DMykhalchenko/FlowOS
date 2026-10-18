// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Infrastructure.Email;

// #8027 — what the host says once at startup about who it may write to. A typo in a key, or an `Email__RecipientPolicy__Enabled=false` left in a host
// `.env`, switches the policy off without a single error; this line is how that shows up in the log of the first start instead of in somebody's inbox.
public static class EmailRecipientPolicyStartupLog
{
    public static string Describe(EmailRecipientPolicyOptions policy)
    {
        if (!policy.Enabled)
            return "E-mail recipient policy: OFF — this host writes to every recipient.";

        var mailboxes = policy.AllowedAddresses.Count
            + (policy.AllowedAddressesCsv ?? string.Empty).Split([',', ';', ' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries).Length;
        var sink = string.IsNullOrWhiteSpace(policy.SinkHost) ? "none (held-back letters are only logged)" : $"{policy.SinkHost}:{policy.SinkPort}";
        return $"E-mail recipient policy: ON — {policy.AllowedDomains.Count} allowed domain(s), {mailboxes} allowed mailbox(es), sink {sink}. Every other letter is held back.";
    }
}
