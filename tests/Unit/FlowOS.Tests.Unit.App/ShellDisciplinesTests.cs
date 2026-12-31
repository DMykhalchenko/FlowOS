// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using Xunit;

namespace FlowOS.Tests.Unit.App;

// #13874 — the list the app carries is the repository's own, read as it stands.
public sealed class ShellDisciplinesTests
{
    [Fact]
    public void TheRepositorysList_IsRead_WithNamesAndElements()
    {
        using var file = typeof(ShellDisciplinesTests).Assembly.GetManifestResourceStream("disciplines.json")!;

        var read = ShellDisciplines.Read(file);

        Assert.NotEmpty(read.GetAll());
        Assert.All(read.GetAll(), entry => Assert.False(string.IsNullOrWhiteSpace(entry.NameUk), entry.Name));
        Assert.True(read.TryGetElement(read.GetAll()[0].Name.ToUpperInvariant(), out var element));
        Assert.Equal(read.GetAll()[0].Element, element);
        Assert.False(read.TryGetElement("no-such-discipline", out _));
    }

    // #13932 — the form of a request offers the list without the private ones, so the app must know them as the host does.
    [Fact]
    public void ThePrivateDisciplines_AreMarked()
    {
        using var file = typeof(ShellDisciplinesTests).Assembly.GetManifestResourceStream("disciplines.json")!;

        var read = ShellDisciplines.Read(file).GetAll();

        Assert.Contains(read, e => e is { Name: "Art Therapy", Confidential: true, Sensitive: true });
        Assert.Contains(read, e => e is { Name: "Hatha", Confidential: false, Sensitive: false });
    }
}
