// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

// Dev/interim ISignedArtifactStore adapter (#5356), the same dev/durable split ADR-0011 gives media and
// #4617 gives the privacy export archive — writes each signed document to a file under an opaque-key
// root. An R2/object-storage adapter behind this same port is a follow-up, not required to close this
// feature: unlike the privacy export store, this content is durable legal evidence with no expiry, so the
// "which backing store" decision deserves its own owner call rather than being made implicitly here.
public sealed class FilesystemSignedArtifactStore : ISignedArtifactStore
{
    private const string ArtifactExtension = ".p7s";

    private readonly string _rootPath;

    public FilesystemSignedArtifactStore(IOptions<FilesystemSignedArtifactStoreOptions> options)
    {
        var rootPath = options.Value.RootPath;
        if (string.IsNullOrWhiteSpace(rootPath))
            throw new InvalidOperationException("platform.signing.artifact_store_root_required");

        _rootPath = rootPath;
    }

    public async Task PutAsync(string reference, byte[] content, CancellationToken cancellationToken = default)
    {
        // #5369 review — the reference carries provider subdirectories (e.g. "filekey/<thumbprint>/<guid>"),
        // unlike FilesystemPrivacyExportStore's single-segment one this CreateDirectory line was copied
        // from, so creating only the root leaves the intermediate directories missing and the first real
        // write throws DirectoryNotFoundException. Create the resolved path's own directory instead.
        var path = ResolvePath(reference);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, content, cancellationToken);
    }

    public async Task<byte[]?> GetAsync(string reference, CancellationToken cancellationToken = default)
    {
        var path = ResolvePath(reference);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken) : null;
    }

    private string ResolvePath(string reference)
    {
        // Defence in depth, exactly as FilesystemPrivacyExportStore does it: a reference is an opaque
        // string a verifier adapter minted, but a store must never let one escape its root.
        if (string.IsNullOrWhiteSpace(reference) || reference.Contains("..", StringComparison.Ordinal))
            throw new InvalidOperationException("platform.signing.invalid_artifact_reference");

        // The reference already contains path separators (e.g. "filekey/<thumbprint>/<guid>") by design —
        // each provider gets its own subdirectory — so, unlike the single-segment privacy-export
        // reference, this one is combined directly rather than filtered through Path.GetFileName.
        var fullPath = Path.GetFullPath(Path.Combine(_rootPath, reference + ArtifactExtension));
        var normalizedRoot = Path.GetFullPath(_rootPath) + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(normalizedRoot, StringComparison.Ordinal))
            throw new InvalidOperationException("platform.signing.invalid_artifact_reference");

        return fullPath;
    }
}
