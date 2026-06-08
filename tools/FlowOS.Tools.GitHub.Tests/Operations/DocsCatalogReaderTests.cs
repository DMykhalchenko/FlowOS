using FlowOS.Tools.GitHub.Operations;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Operations;

public sealed class DocsCatalogReaderTests
{
    [Fact]
    public void Read_ParsesEntries_AndNormalizesPaths()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path,
                "# FlowOS Documentation Map\n" +
                "\n" +
                "## Architecture\n" +
                "\n" +
                "- `architecture/data-model.md` — concrete table/column conventions\n" +
                "- `architecture/stack.md` — canonical technology stack\n" +
                "\n" +
                "Some prose that is not an entry.\n" +
                "- not a doc entry without backticks\n");

            var entries = DocsCatalogReader.Read(path);

            Assert.Equal(2, entries.Count);
            Assert.Contains(entries, e => e.Path == "docs/architecture/data-model.md" && e.Description == "concrete table/column conventions");
            Assert.Contains(entries, e => e.Path == "docs/architecture/stack.md");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Read_ReturnsEmpty_WhenFileMissing()
    {
        var entries = DocsCatalogReader.Read(Path.Combine(Path.GetTempPath(), "flowos-no-such-readme-xyz.md"));

        Assert.Empty(entries);
    }
}
