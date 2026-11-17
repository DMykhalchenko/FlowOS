// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.CRM.Domain.ValueObjects;

// DEC-281 item 2 (D28-B2, K4) — «Новини простору»: a SEPARATE consent, off by default, to the space's mailings (new classes, changes to the schedule). Without it only the messages about the booking
// arrive. It is the space's own and sits on the Client, not on the platform account: a person without an account has no actor, and withdraws it by a link in the message.
// Version is the version of the consent wording the person saw.
public sealed record MarketingConsent
{
    public DateTimeOffset GivenAtUtc { get; }
    public int Version { get; }
    public MarketingConsentChannel Channel { get; }

    public MarketingConsent(DateTimeOffset givenAtUtc, int version, MarketingConsentChannel channel)
    {
        if (version < 1)
            throw new InvalidOperationException("crm.marketing_consent_version_invalid");
        if (!Enum.IsDefined(channel))
            throw new InvalidOperationException("crm.marketing_consent_channel_invalid");

        GivenAtUtc = givenAtUtc;
        Version = version;
        Channel = channel;
    }
}
