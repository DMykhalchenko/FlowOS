// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// How an export archive is addressed and what it is: the opaque storage key, and the one format the
/// owner ruled on #4539 (a ZIP of JSON, no password).
/// </summary>
public static class PrivacyExportArtifact
{
    public const string ContentType = "application/zip";

    private const int ReferenceBytes = 16;

    /// <summary>
    /// A fresh, non-enumerable storage key.
    /// </summary>
    /// <remarks>
    /// Drawn from the cryptographic RNG rather than <c>Guid.NewGuid()</c>: the key is the second half of
    /// the confidentiality model behind the delivery token (private bucket, non-enumerable key, expiring
    /// token — ADR-0011's model, restated in the owner ruling), so it is a secret and is generated like
    /// one. A v4 GUID would in practice be fine and is still guessable-adjacent vocabulary; 128 bits from
    /// the RNG says what is meant. Hex, and a single path segment, so a filesystem adapter can treat it
    /// as a folder name without any escaping question arising.
    /// </remarks>
    public static string NewReference() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(ReferenceBytes)).ToLowerInvariant();
}
