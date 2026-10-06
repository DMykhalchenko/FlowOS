using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #6106 — EnrollmentsId was added to the ring by #5246 with no glyph of its own, so
// WorkspaceTileIcons.For() silently fell back to the generic dot. (The «Шляхи» tile left the ring with its
// feed cell, #6954 — it is a settings catalogue now and carries no workspace tile.)
public sealed class WorkspaceTileIconsTests
{
    [Fact]
    public void For_Enrollments_ReturnsRealGlyph_NotFallbackDot()
    {
        var markup = WorkspaceTileIcons.For(FeedGroupPolicy.EnrollmentsId).Value;

        Assert.DoesNotContain("cx=\"12\" cy=\"12\" r=\"1.4\"", markup);
        Assert.Contains("<path d=\"M12 5v16\"/>", markup);
    }

    // #6296 — «Студії» merges «Запити»/«Оренда приміщень» into one workspace tile. Guards against exactly
    // the class of gap this file exists for: a new/renamed tile id silently falling back to the dot.
    [Fact]
    public void For_StudioRelations_ReturnsRealGlyph_NotFallbackDot()
    {
        var markup = WorkspaceTileIcons.For(FeedGroupPolicy.StudioRelationsId).Value;

        Assert.DoesNotContain("cx=\"12\" cy=\"12\" r=\"1.4\"", markup);
        Assert.Contains("<path d=\"M2 20h3\"/>", markup);
    }
}
