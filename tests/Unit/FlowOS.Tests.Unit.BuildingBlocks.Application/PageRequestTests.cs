using FlowOS.BuildingBlocks.Application.Pagination;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

// #2602 — `Skip` is `(Page - 1) * PageSize`, so a page of 0 is not an off-by-one: it is a NEGATIVE OFFSET,
// and Postgres refuses it outright (`2201X: OFFSET must not be negative`). Two callers built
// `new PageRequest(0, n)` by hand — one of them on the path every waitlist promotion takes — so a freed seat
// threw instead of being offered to anyone.
//
// The invariant is therefore not "callers should use Of()". It is that **Skip can never be negative**, and
// it is tested on the CONSTRUCTOR, because the constructor is what the two broken callers used.
public sealed class PageRequestTests
{
    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(int.MinValue, 20)]
    public void APageBelowOne_IsClampedToTheFirstPage_NotANegativeOffset(int page, int size)
    {
        var request = new PageRequest(page, size);

        Assert.Equal(1, request.Page);
        Assert.Equal(0, request.Skip);
    }

    [Fact]
    public void TheFactoryAndTheConstructor_AgreeNow()
    {
        Assert.Equal(PageRequest.Of(0, 10), new PageRequest(0, 10));
        Assert.Equal(PageRequest.Of(3, 25), new PageRequest(3, 25));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(PageRequest.MaxPageSize + 1)]
    public void APageSizeOutsideItsBounds_IsClamped(int size)
    {
        var request = new PageRequest(1, size);

        Assert.InRange(request.PageSize, 1, PageRequest.MaxPageSize);
    }

    [Fact]
    public void AValidPage_IsLeftAlone()
    {
        var request = new PageRequest(4, 25);

        Assert.Equal(4, request.Page);
        Assert.Equal(25, request.PageSize);
        Assert.Equal(75, request.Skip);
    }

    // The one that would have caught both live defects, stated as the invariant it is.
    [Theory]
    [InlineData(0, 10)]
    [InlineData(-3, 20)]
    [InlineData(1, 0)]
    [InlineData(7, 50)]
    public void Skip_IsNeverNegative_ForAnyInput(int page, int size)
        => Assert.True(new PageRequest(page, size).Skip >= 0);
}
