// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// FlowFilter's «Дисципліна» predicate (#8115): a class matches when its discipline slug is one chosen; a class with no discipline
// matches none, so narrowing never keeps a class that has no practice.
public sealed class FeedFilterDisciplineTests
{
    private static FeedEventItemDto Row(string? discipline) =>
        new(Guid.NewGuid(), "Клас", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1), "Студія", "Марія Б.", DisciplineKey: discipline);

    private static readonly IReadOnlySet<string> Chosen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "vinyasa", "yin" };

    [Fact]
    public void AChosenDiscipline_Matches() => Assert.True(FeedFilter.MatchesDisciplines(Row("yin"), Chosen));

    [Fact]
    public void TheSlugIsComparedWithoutCase() => Assert.True(FeedFilter.MatchesDisciplines(Row("Vinyasa"), Chosen));

    [Fact]
    public void AnotherDiscipline_DoesNotMatch() => Assert.False(FeedFilter.MatchesDisciplines(Row("hatha"), Chosen));

    [Fact]
    public void AClassWithNoDiscipline_MatchesNone() => Assert.False(FeedFilter.MatchesDisciplines(Row(null), Chosen));
}
