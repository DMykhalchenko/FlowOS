using Bunit;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// FlowCard's avatar letter and meta glyph on an ordinary event row (#4023). These lived beside the membership-plan
// cell's tests until #6955 moved that catalogue to settings; the cases that never depended on a plan stayed.
public sealed class FlowCardAvatarAndMetaTests : FlowOSTestContext
{
    // An ordinary event row draws the location pin. This was the control for the membership-plan row's own glyph
    // (#4023) — that row left the feed in #6955, but «the pin still renders for events» is worth keeping on its own.
    [Fact]
    public void EventRow_MetaLine_StillCarriesTheLocationPin()
    {
        var cut = Render<FlowCard>(parameters => parameters.Add(p => p.Item, new PinnedEventRow()));

        var glyph = cut.Find(".fc-loc svg");

        // The pin sits beside the location text, so it is hidden from a screen reader and never named by its key (D33-I5).
        Assert.Equal("true", glyph.GetAttribute("aria-hidden"));
        Assert.Null(glyph.GetAttribute("aria-label"));
    }

    // A CONTENT-FREE eyebrow is not an empty one: PractitionerDiscoveryFeedSource composes its context by
    // joining disciplines with " · ", so a row with none yields separators and no content. An empty-or-blank
    // test lets that through and draws «·» as the avatar's letter — the same defect as the "?", one rung
    // quieter, because a punctuation glyph reads as a rendering hiccup rather than as a wrong statement.
    [Theory]
    [InlineData(" · ")]
    [InlineData("   ")]
    [InlineData("")]
    public void Row_WhoseEyebrowCarriesNoLetter_TakesItsInitialFromTheEssence(string eyebrow)
    {
        var cut = Render<FlowCard>(parameters => parameters.Add(p => p.Item, new PinnedEventRow
        {
            Instructor = null,
            Eyebrow = eyebrow,
            Practice = "Ранкова Хатха",
        }));

        Assert.Equal("Р", cut.Find(".fc-avatar text").TextContent);
    }

    // The control: "?" is still what a row that names nothing anywhere renders — the fallback widened the
    // ladder, it did not delete its last rung.
    [Fact]
    public void Row_ThatNamesNothingAtAll_StillRendersTheQuestionMark()
    {
        var cut = Render<FlowCard>(parameters => parameters.Add(p => p.Item, new PinnedEventRow
        {
            Instructor = null,
            Eyebrow = " · ",
            Practice = "—",
        }));

        Assert.Equal("?", cut.Find(".fc-avatar text").TextContent);
    }

    private sealed record PinnedEventRow : IEventFeedItem
    {
        // A stable literal, not Guid.NewGuid(): a property that answers differently on every read is a
        // non-deterministic double the day the row gains an @key or any identity-based re-render.
        public string? Instructor { get; init; } = "Олена";
        public string Eyebrow { get; init; } = "Синтез";
        public string Practice { get; init; } = "Ранкова Хатха";

        public Guid Id => new("4023e0e0-0000-4000-8000-000000000001");
        public string Title => Practice;
        public string? AccentElement => "wood";
        public FeedItemKind Kind => FeedItemKind.Schedule;
        public DateTimeOffset FeedTime => DateTimeOffset.UtcNow;
        public DateTimeOffset StartUtc => DateTimeOffset.UtcNow.AddHours(2);
        public DateTimeOffset EndUtc => DateTimeOffset.UtcNow.AddHours(3);
        public string? InstructorName => Instructor;
        public string? InstructorPhotoUrl => null;
        public string StudioName => Eyebrow;
        public string? Location => "Головний зал";
        public int CapacityTotal => 0;
        public int? CapacityBooked => null;
        public Guid? BookingId => null;
    }
}
