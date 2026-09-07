// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

/// <summary>
/// The qualified-CA trust anchors <see cref="FileKeyVerifier"/> chains a submitted certificate against
/// (#5356). Configuration key <c>Signing:FileKey</c>.
/// </summary>
/// <remarks>
/// Each entry is one PEM-encoded X.509 certificate for a root or intermediate ЦСК the platform accepts —
/// there is no "accept the OS trust store" fallback, because that store answers "is this CA trusted by
/// this machine's OS vendor", not "is this CA one of Ukraine's accredited qualified providers", and the
/// two lists are not the same. Shipped empty: an owner-provided CA bundle is a deployment decision, not a
/// default this feature can safely assume.
/// </remarks>
public sealed class FileKeyVerifierOptions
{
    public const string SectionName = "Signing:FileKey";

    public IReadOnlyList<string> TrustedCertificatesPem { get; init; } = [];
}
