using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

public sealed class RecipientRefTests
{
    [Fact]
    public void ForActor_RoundTripsThroughItsStringForm()
    {
        var id = Guid.NewGuid();

        Assert.True(RecipientRef.TryParse(RecipientRef.ForActor(id).ToString(), out var parsed));
        Assert.True(parsed.IsActor);
        Assert.False(parsed.IsClient);
        Assert.Equal(id, parsed.Id);
    }

    [Fact]
    public void ForClient_RoundTripsThroughItsStringForm()
    {
        var id = Guid.NewGuid();

        Assert.True(RecipientRef.TryParse(RecipientRef.ForClient(id).ToString(), out var parsed));
        Assert.True(parsed.IsClient);
        Assert.False(parsed.IsActor);
        Assert.Equal(id, parsed.Id);
    }

    // #2671 — a teacher is nobody's client, so this is the ONLY form that can name one. Before the fix
    // there was no parser that would accept it on the way IN: the request guard demanded `client:`.
    [Fact]
    public void TryParse_AcceptsAnActorRef()
    {
        var id = Guid.NewGuid();

        Assert.True(RecipientRef.TryParse($"actor:{id}", out var parsed));
        Assert.True(parsed.IsActor);
        Assert.Equal(id, parsed.Id);
    }

    // The two hand-rolled parsers this VO replaced disagreed here — the dispatcher compared
    // case-insensitively, the request guard did not — so a ref could pass validation and then fail to
    // route, or the reverse. One parser, one answer.
    [Theory]
    [InlineData("ACTOR")]
    [InlineData("Actor")]
    [InlineData("CLIENT")]
    [InlineData("Client")]
    public void TryParse_IsCaseInsensitiveOnTheKind(string kind)
    {
        Assert.True(RecipientRef.TryParse($"{kind}:{Guid.NewGuid()}", out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("actor")]
    [InlineData("actor:")]
    [InlineData("actor:not-a-guid")]
    [InlineData("studio:00000000-0000-0000-0000-000000000001")]
    [InlineData("00000000-0000-0000-0000-000000000001")]
    public void TryParse_RejectsAnythingThatNamesNobody(string value)
    {
        Assert.False(RecipientRef.TryParse(value, out _));
    }

    [Fact]
    public void TryParse_RejectsNull()
    {
        Assert.False(RecipientRef.TryParse(null, out _));
    }

    // An actor ref and a client ref carrying the SAME guid are not the same recipient — one is a person,
    // the other a studio's row. Nothing may treat them as interchangeable.
    [Fact]
    public void AnActorAndAClientWithTheSameId_AreNotEqual()
    {
        var id = Guid.NewGuid();

        Assert.NotEqual(RecipientRef.ForActor(id), RecipientRef.ForClient(id));
    }
}
