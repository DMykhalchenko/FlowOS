// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Privacy;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Privacy;

/// <summary>
/// Dev <see cref="IPrivacyExportStore"/> adapter writing each archive to a file under an opaque-key
/// root — the same dev/durable pair ADR-0011 gives media, with <see cref="R2PrivacyExportStore"/> as the
/// production target behind the same port.
/// </summary>
public sealed class FilesystemPrivacyExportStore : IPrivacyExportStore
{
    private const string ArchiveExtension = ".zip";

    private readonly string _rootPath;

    public FilesystemPrivacyExportStore(IOptions<FilesystemPrivacyExportStoreOptions> options)
    {
        var rootPath = options.Value.RootPath;
        if (string.IsNullOrWhiteSpace(rootPath))
            throw new InvalidOperationException("privacy.export_filesystem_root_required");

        _rootPath = rootPath;
    }

    public async Task PutAsync(string reference, byte[] content, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_rootPath);
        await File.WriteAllBytesAsync(ResolvePath(reference), content, cancellationToken);
    }

    public async Task<byte[]?> GetAsync(string reference, CancellationToken cancellationToken = default)
    {
        var path = ResolvePath(reference);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken) : null;
    }

    public Task DeleteAsync(string reference, CancellationToken cancellationToken = default)
    {
        // Existence-checked rather than relying on File.Delete's own tolerance: it no-ops on a missing
        // FILE but throws on a missing directory, which is the ordinary state of a dev machine that has
        // never assembled an export.
        var path = ResolvePath(reference);
        if (File.Exists(path))
            File.Delete(path);

        return Task.CompletedTask;
    }

    private string ResolvePath(string reference)
    {
        // Defence in depth, exactly as FilesystemMediaStore does it: references are generated opaque hex,
        // but a store must never let one escape its root — and what this one holds is a complete personal
        // dossier, so a traversal here reads or overwrites somebody's file rather than an avatar.
        if (string.IsNullOrWhiteSpace(reference)
            || reference != Path.GetFileName(reference)
            || reference.Contains("..", StringComparison.Ordinal))
            throw new InvalidOperationException("privacy.export_invalid_reference");

        return Path.Combine(_rootPath, reference + ArchiveExtension);
    }
}
