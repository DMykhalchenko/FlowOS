using FlowOS.Web.Feed;

namespace FlowOS.Tests.Component;

// #2530 (page-canon §6c B) — a class happens SOMEWHERE. IEventFeedItem.Location was hardcoded null in
// every projection: the feed row has a location slot and FlowCard draws a pin for it, and nothing ever
// filled it, so every class in every feed happened nowhere.
public sealed class FeedPlaceTests
{
    private static readonly Guid HallId = Guid.NewGuid();
    private static readonly Dictionary<Guid, string> Halls = new() { [HallId] = "Головний зал" };

    // The hall is the more specific of the two, so it wins when both are known: in your own studio's feed
    // you already know the studio, and the hall is what tells you where to walk.
    [Fact]
    public void TheHallWins_WhenTheClassHasOne()
    {
        Assert.Equal("Головний зал", FeedSlotMapper.Place(HallId, Halls, city: "Київ"));
    }

    // A class with no hall is not placeless: in a feed of studios you have never visited, the city is what
    // tells you whether you can get there at all.
    [Fact]
    public void TheCityStandsIn_WhenTheClassHasNoHall()
    {
        Assert.Equal("Київ", FeedSlotMapper.Place(hallId: null, Halls, city: "Київ"));
    }

    // A hall id that resolves to nothing (a deleted hall, a stale projection) must fall back to the city
    // rather than to null — the row would otherwise silently lose its place because of a dangling id.
    [Fact]
    public void AnUnresolvableHall_FallsBackToTheCity()
    {
        Assert.Equal("Київ", FeedSlotMapper.Place(Guid.NewGuid(), Halls, city: "Київ"));
    }

    // Honest absence: when neither is known the row says nothing rather than printing an empty pin.
    [Fact]
    public void NoHallAndNoCity_IsNoPlace()
    {
        Assert.Null(FeedSlotMapper.Place(hallId: null, Halls, city: null));
        Assert.Null(FeedSlotMapper.Place(hallId: null, Halls, city: "   "));
    }

    // #6978 — an online class has no hall, so without this the row fell through to the studio's city and
    // told a reader an online class could be reached on foot. No place is the honest answer, with or without
    // a city, and even if a stale hall id were somehow still attached.
    [Fact]
    public void AnOnlineClass_HasNoPlace_NotTheStudiosCity()
    {
        Assert.Null(FeedSlotMapper.Place(hallId: null, Halls, city: "Київ", isOnline: true));
        Assert.Null(FeedSlotMapper.Place(HallId, Halls, city: "Київ", isOnline: true));
    }
}
