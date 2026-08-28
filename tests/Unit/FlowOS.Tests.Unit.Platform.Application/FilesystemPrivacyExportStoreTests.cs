using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Privacy;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>
/// #4617 — the dev adapter behind <see cref="IPrivacyExportStore"/>, against the real filesystem.
/// </summary>
/// <remarks>
/// It runs in every gate rather than behind <c>RequiresContainer</c>: what it proves — an archive comes
/// back byte-identical, a missing one is null rather than an exception, and a reference cannot escape the
/// root — needs a directory, not a database, and the traversal guard is the half worth learning about
/// early. The R2 adapter's own round trip is not testable without the bucket; the two share this port
/// exactly so the code above them is proved once, here.
/// </remarks>
public sealed class FilesystemPrivacyExportStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "flowos-export-" + Guid.NewGuid().ToString("N"));

    private FilesystemPrivacyExportStore AStore() =>
        new(Options.Create(new FilesystemPrivacyExportStoreOptions { RootPath = _root }));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task AnArchive_ComesBackAsItWentIn()
    {
        var reference = PrivacyExportArtifact.NewReference();
        byte[] archive = [0x50, 0x4B, 0x03, 0x04, 0x00, 0xFF, 0x10];

        await AStore().PutAsync(reference, archive);

        Assert.Equal(archive, await AStore().GetAsync(reference));
    }

    // Null, not an exception: the download endpoint renders a package whose bytes are gone as the same
    // flat 404 as a wrong token, and it can only do that if the store answers rather than throws.
    [Fact]
    public async Task AnArchiveThatWasNeverStored_IsNull()
    {
        Assert.Null(await AStore().GetAsync(PrivacyExportArtifact.NewReference()));
    }

    [Fact]
    public async Task DeleteRemovesIt_AndDeletingAgainIsHarmless()
    {
        var reference = PrivacyExportArtifact.NewReference();
        await AStore().PutAsync(reference, [1, 2, 3]);

        await AStore().DeleteAsync(reference);
        await AStore().DeleteAsync(reference);

        Assert.Null(await AStore().GetAsync(reference));
    }

    // The root has never been written to — the ordinary state of a dev machine that has assembled no
    // export. File.Delete no-ops on a missing file but throws on a missing directory.
    [Fact]
    public async Task DeletingFromAnEmptyRoot_IsHarmless()
    {
        await AStore().DeleteAsync(PrivacyExportArtifact.NewReference());
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("nested/key")]
    [InlineData("")]
    public async Task AReferenceThatWouldEscapeTheRoot_IsRefused(string reference)
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => AStore().GetAsync(reference));
        Assert.Equal("privacy.export_invalid_reference", error.Message);
    }

    // The key is the second half of the confidentiality model behind the token, so two of them must not
    // collide and neither may be guessable from the other.
    [Fact]
    public void EveryGeneratedReference_IsDistinct()
    {
        var references = Enumerable.Range(0, 500).Select(_ => PrivacyExportArtifact.NewReference()).ToList();

        Assert.Equal(references.Count, references.Distinct(StringComparer.Ordinal).Count());
        Assert.All(references, r => Assert.Equal(32, r.Length));
    }
}
