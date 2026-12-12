// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// DEC-324 (D38-L2) / DEC-339 item 3 (#7628) — the notices about the platform's own legal documents.
public static class LegalNotificationTemplateKeys
{
    // A newer version of the terms, the privacy policy, the offer or the refund policy is announced and takes effect at a date at least fourteen days ahead.
    // One key for every document: the parameters carry the number and the day, never a localized noun (they are stored at request time, the text is localized at delivery).
    public const string VersionAnnounced = "legal.version_announced";

    public const string VersionParameter = "Version";
    public const string EffectiveFromParameter = "EffectiveFrom";
}
