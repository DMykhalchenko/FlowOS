// SPDX-License-Identifier: Apache-2.0
using System.Runtime.CompilerServices;
using FlowOS.BuildingBlocks.Domain.Media;
using Microsoft.Extensions.Options;

namespace FlowOS.Media;

/// <summary>
/// Dev/interim <see cref="IMediaStore"/> adapter that writes renditions to the local filesystem
/// under an opaque-key folder. **Not the durable production path** (ADR-0011) — a private-R2
/// adapter replaces it behind the port. Each rendition is a <c>{variant}.bin</c> bytes file
/// plus a <c>{variant}.type</c> content-type sidecar; an asset is the <c>{key}</c> folder.
/// </summary>
public sealed class FilesystemMediaStore : IMediaStore
{
    private const string BytesExtension = ".bin";
    private const string ContentTypeExtension = ".type";

    private readonly string _rootPath;

    public FilesystemMediaStore(IOptions<FilesystemMediaStoreOptions> options)
    {
        var rootPath = options.Value.RootPath;
        if (string.IsNullOrWhiteSpace(rootPath))
            throw new InvalidOperationException("media.filesystem_root_required");

        _rootPath = rootPath;
    }

    public async Task PutAsync(MediaRef reference, MediaVariant variant, MediaContent content, CancellationToken cancellationToken = default)
    {
        var assetDirectory = ResolveAssetDirectory(reference);
        Directory.CreateDirectory(assetDirectory);

        await File.WriteAllBytesAsync(Path.Combine(assetDirectory, variant + BytesExtension), content.Bytes, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(assetDirectory, variant + ContentTypeExtension), content.ContentType, cancellationToken);
    }

    public async Task<MediaContent?> GetAsync(MediaRef reference, MediaVariant variant, CancellationToken cancellationToken = default)
    {
        var assetDirectory = ResolveAssetDirectory(reference);
        var bytesPath = Path.Combine(assetDirectory, variant + BytesExtension);
        var contentTypePath = Path.Combine(assetDirectory, variant + ContentTypeExtension);

        if (!File.Exists(bytesPath) || !File.Exists(contentTypePath))
            return null;

        var bytes = await File.ReadAllBytesAsync(bytesPath, cancellationToken);
        var contentType = await File.ReadAllTextAsync(contentTypePath, cancellationToken);
        return new MediaContent(bytes, contentType);
    }

    public Task DeleteAsync(MediaRef reference, CancellationToken cancellationToken = default)
    {
        var assetDirectory = ResolveAssetDirectory(reference);
        if (Directory.Exists(assetDirectory))
            Directory.Delete(assetDirectory, recursive: true);

        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<StoredMediaAsset> ListAsync(
        string keyPrefix, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(_rootPath))
            yield break;

        foreach (var assetDirectory in Directory.EnumerateDirectories(_rootPath, keyPrefix + "*"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var files = Directory.GetFiles(assetDirectory);
            var lastWrite = files.Length == 0
                ? Directory.GetLastWriteTimeUtc(assetDirectory)
                : files.Max(File.GetLastWriteTimeUtc);
            yield return new StoredMediaAsset(
                MediaRef.From(Path.GetFileName(assetDirectory)), new DateTimeOffset(lastWrite, TimeSpan.Zero));
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    private string ResolveAssetDirectory(MediaRef reference)
    {
        var key = reference.Key;

        // Defence in depth: keys are generated opaque GUIDs, but the store must never let a key
        // escape its root, so reject anything that is not a single safe path segment.
        if (string.IsNullOrWhiteSpace(key) || key != Path.GetFileName(key) || key.Contains("..", StringComparison.Ordinal))
            throw new InvalidOperationException("media.invalid_key");

        return Path.Combine(_rootPath, key);
    }
}
