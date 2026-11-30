// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

public sealed class ClipPathsTests
{
    private static readonly string Repo = Path.Combine(Path.GetTempPath(), "repo");

    [Fact]
    public void RequireOutside_RefusesAPathInsideTheRepository()
    {
        var error = Assert.Throws<InvalidOperationException>(() => ClipPaths.RequireOutside(Path.Combine(Repo, "docs", "take"), Repo, "output folder"));

        Assert.Contains("clip.inside_repository", error.Message);
        Assert.Contains("output folder", error.Message);
    }

    [Fact]
    public void RequireOutside_RefusesTheRepositoryItself() =>
        Assert.Throws<InvalidOperationException>(() => ClipPaths.RequireOutside(Repo, Repo, "scenario file"));

    [Fact]
    public void RequireOutside_AcceptsASiblingWhoseNameStartsTheSame() =>
        Assert.Equal(Path.GetFullPath(Repo + "-takes"), ClipPaths.RequireOutside(Repo + "-takes", Repo, "output folder"));
}
