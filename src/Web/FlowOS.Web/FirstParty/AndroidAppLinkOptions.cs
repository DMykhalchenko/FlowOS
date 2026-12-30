// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.FirstParty;

// ADR-0032: the Android builds allowed to open this host's https links as the app. Section "FirstPartyAuth", beside the clients; nothing is listed by default.
public sealed class AndroidAppLinkOptions
{
    public const string SectionName = "FirstPartyAuth";

    public List<AndroidApp> AndroidApps { get; set; } = [];

    public sealed class AndroidApp
    {
        public string PackageName { get; set; } = string.Empty;

        // SHA-256 of the signing certificate, as keytool prints it («AA:BB:…»). It is public: every installed copy carries the certificate.
        public List<string> CertificateFingerprints { get; set; } = [];
    }
}
