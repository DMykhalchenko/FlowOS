// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.ValueObjects;

// DEC-281 items 3-4 (D28-B3, B4) — what a person agreed to by the act of booking: the versions of the platform terms and of the privacy policy that were in force, when, and at which door.
// Separate from AttributionInfo (where the visitor came from) and from Client.GdprConsentGiven (a flag that names no version). The versions are LegalDocument.Version numbers of the platform
// documents, so «what did this person agree to» is answerable from the product.
public sealed record ConsentRecord
{
    public int TermsVersion { get; }
    public int PolicyVersion { get; }
    public DateTimeOffset AtUtc { get; }
    public ConsentChannel Channel { get; }

    public ConsentRecord(int termsVersion, int policyVersion, DateTimeOffset atUtc, ConsentChannel channel)
    {
        if (termsVersion < 1 || policyVersion < 1)
            throw new InvalidOperationException("booking.consent_version_invalid");
        if (!Enum.IsDefined(channel))
            throw new InvalidOperationException("booking.consent_channel_invalid");

        TermsVersion = termsVersion;
        PolicyVersion = policyVersion;
        AtUtc = atUtc;
        Channel = channel;
    }
}
