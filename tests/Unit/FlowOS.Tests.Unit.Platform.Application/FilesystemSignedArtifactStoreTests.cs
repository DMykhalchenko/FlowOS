// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>
/// #5369 review — the dev adapter behind <see cref="ISignedArtifactStore"/>, against the real filesystem.
/// </summary>
/// <remarks>
/// Filed because it did not exist: both handler tests for this feature go through
/// <c>FakeSignedArtifactStore</c>, so a green run there was never evidence about this class — and the
/// reference this store actually receives is multi-segment ("filekey/&lt;thumbprint&gt;/&lt;guid&gt;",
/// <see cref="FlowOS.Modules.Platform.Infrastructure.Subscriptions.FileKeyVerifier"/>), unlike
/// <c>FilesystemPrivacyExportStoreTests</c>'s single-segment reference this suite's shape was copied from.
/// A single-segment-only test would have passed against the exact bug the review found.
/// </remarks>
public sealed class FilesystemSignedArtifactStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "flowos-signed-artifacts-" + Guid.NewGuid().ToString("N"));

    private FilesystemSignedArtifactStore AStore() =>
        new(Options.Create(new FilesystemSignedArtifactStoreOptions { RootPath = _root }));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static string AMultiSegmentReference() => $"filekey/{Guid.NewGuid():N}/{Guid.NewGuid():N}.p7s";

    // The regression itself: PutAsync used to create only the root, so the first real write — always
    // multi-segment in production — threw DirectoryNotFoundException before ever reaching WriteAllBytesAsync.
    [Fact]
    public async Task AnArtifact_ComesBackAsItWentIn_WithAMultiSegmentReference()
    {
        var reference = AMultiSegmentReference();
        byte[] artifact = [0x30, 0x82, 0x01, 0x00, 0xFF];

        await AStore().PutAsync(reference, artifact, "application/pkcs7-signature");

        Assert.Equal(artifact, await AStore().GetAsync(reference));
    }

    // Two references sharing the same thumbprint segment must not collide on their intermediate directory —
    // the real shape (one thumbprint, many signed documents over time).
    [Fact]
    public async Task TwoArtifacts_UnderTheSameThumbprintSegment_BothPersist()
    {
        var thumbprint = Guid.NewGuid().ToString("N");
        var referenceA = $"filekey/{thumbprint}/{Guid.NewGuid():N}.p7s";
        var referenceB = $"filekey/{thumbprint}/{Guid.NewGuid():N}.p7s";

        var store = AStore();
        await store.PutAsync(referenceA, [1], "application/pkcs7-signature");
        await store.PutAsync(referenceB, [2], "application/pkcs7-signature");

        Assert.Equal([1], await store.GetAsync(referenceA));
        Assert.Equal([2], await store.GetAsync(referenceB));
    }

    // #6035 — a rendered-but-unsigned document (a different extension, the same store).
    [Fact]
    public async Task ARenderedDocument_ComesBackAsItWentIn_WithAPdfReference()
    {
        var reference = $"platform/signing/{Guid.NewGuid():N}.pdf";
        byte[] content = [0x25, 0x50, 0x44, 0x46];

        await AStore().PutAsync(reference, content, "application/pdf");

        Assert.Equal(content, await AStore().GetAsync(reference));
    }

    [Fact]
    public async Task AnArtifactThatWasNeverStored_IsNull()
    {
        Assert.Null(await AStore().GetAsync(AMultiSegmentReference()));
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("filekey/../../escape")]
    [InlineData("")]
    public async Task AReferenceThatWouldEscapeTheRoot_IsRefused(string reference)
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => AStore().GetAsync(reference));
        Assert.Equal("platform.signing.invalid_artifact_reference", error.Message);
    }
}
