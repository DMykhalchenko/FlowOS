// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using Xunit;

namespace FlowOS.Tests.Unit.App;

// #13932 — the cities the app offers in a request are the repository's own, read as they stand.
public sealed class ShellCitiesTests
{
    [Fact]
    public void TheRepositorysList_IsRead_WithNamesSpellingsAndDistricts()
    {
        using var file = typeof(ShellCitiesTests).Assembly.GetManifestResourceStream("cities.json")!;

        var read = ShellCities.Read(file);

        Assert.All(read.All, city => Assert.False(string.IsNullOrWhiteSpace(city.Slug) || string.IsNullOrWhiteSpace(city.NameUk), city.Slug));
        Assert.All(read.All, city => Assert.NotEmpty(city.Aliases));
        Assert.True(read.TryGetBySlug("kyiv", out var kyiv));
        Assert.True(kyiv.TryGetDistrict("podil", out var podil));
        Assert.Equal(("Київ", "Поділ"), (kyiv.NameUk, podil.NameUk));
        Assert.True(read.TryResolveLocality(" kyiv ", out var spelled));
        Assert.Same(kyiv, spelled);
        Assert.False(read.TryGetBySlug("atlantis", out _));
        Assert.False(read.TryResolveLocality(null, out _));
    }
}
