// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X85 (#7669, boards CalendarMonthTwoDisciplines, EventStudentBookedTwoDisciplines).
public sealed class TwoDisciplinesTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = new(2031, 3, 4, 17, 0, 0, TimeSpan.Zero);

    private static string? ElementOf(string slug) => slug switch { "vinyasa" => "Wood", "sound" => "Water", _ => null };

    private static IEventFeedItem Item(string? first, string? second) =>
        new FeedEventItemDto(Guid.NewGuid(), "Клас", Start, Start.AddHours(1), "Простір", "Марія", DisciplineKey: first, SecondDisciplineKey: second,
            Role: CalendarEventRole.Teaching);

    [Fact]
    public void AClassOfTwo_DrawsTwoElementDots_InPlaceOfItsRoleDot()
    {
        var one = CalendarDayDots.Of([Item("vinyasa", null)], ElementOf);
        var two = CalendarDayDots.Of([Item("vinyasa", "sound")], ElementOf);

        Assert.Equal(["fcal-dot--teaching"], one);
        Assert.Equal(["flow-el-wood", "flow-el-water"], two);
    }

    [Fact]
    public void AnUnknownElement_KeepsTheRoleDot() =>
        Assert.Equal(["fcal-dot--teaching"], CalendarDayDots.Of([Item("vinyasa", "chess")], ElementOf));

    [Theory]
    [InlineData(2, 2)]
    [InlineData(1, 0)]
    public void TheClassCard_NamesBothDisciplines_OnlyForAClassOfTwo(int count, int lines)
    {
        Services.AddSingleton<IDisciplineTaxonomyReader>(new Taxonomy());
        var cut = Render<EventStudentView>(p => p
            .Add(c => c.Title, "Вечірня віньяса").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddMinutes(75))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.TeacherName, "Марія Бондар")
            .Add(c => c.Disciplines, new[] { "vinyasa", "sound" }.Take(count).ToArray()));

        Assert.NotNull(cut.Find(".esv-title"));
        Assert.Equal(lines, cut.FindAll(".esv-discipline").Count);
        Assert.Equal(lines > 0 ? 1 : 0, cut.FindAll(".esv-discipline-dot.flow-el-water").Count);
    }

    private sealed class Taxonomy : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = ElementOf(disciplineName) ?? string.Empty;
            return element.Length > 0;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => [new("vinyasa", "Wood"), new("sound", "Water")];
    }
}
