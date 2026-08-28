// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// Port for the bytes of an assembled data-export package, addressed by the opaque reference the
/// package aggregate carries (#4617, ADR-0011's port/adapter shape).
/// </summary>
/// <remarks>
/// <para><b>Deliberately not <c>IMediaStore</c></b>, per the owner-recorded decision on #4539. The two
/// stores differ in every dimension that matters: retention (an export expires and is collected; media
/// is durable), access control (an expiring token anybody may hold vs owner scope on every read), and
/// content class (a complete personal dossier vs an avatar). <c>MediaRef</c>/<c>MediaVariant</c>
/// semantics do not fit a package that has no variants. What IS reused is the R2 adapter's mechanism,
/// not its port.</para>
///
/// <para>The reference is an opaque, non-enumerable key (<see cref="PrivacyExportArtifact.NewReference"/>)
/// and never a URL: the store owns how bytes are addressed, so the stored row survives the storage
/// moving — the same rule <c>FlowOSUser.AvatarRef</c> follows. A caller that put a URL in this column
/// would also be publishing a second, unexpiring way to reach the dossier.</para>
///
/// <para>Three methods, no listing operation, on purpose. Nothing in this feature enumerates packages by
/// key, and an adapter that could list them would be a way to walk every stored dossier.</para>
/// </remarks>
public interface IPrivacyExportStore
{
    /// <summary>Store (or overwrite) the archive for one reference.</summary>
    Task PutAsync(string reference, byte[] content, CancellationToken cancellationToken = default);

    /// <summary>Read the archive, or <c>null</c> if it is not there.</summary>
    Task<byte[]?> GetAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>Delete the archive. Idempotent — a missing archive is a no-op.</summary>
    Task DeleteAsync(string reference, CancellationToken cancellationToken = default);
}
