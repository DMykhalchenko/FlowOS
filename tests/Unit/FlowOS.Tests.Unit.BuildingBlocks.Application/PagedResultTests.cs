using FlowOS.BuildingBlocks.Application.Pagination;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public sealed class PagedResultTests
{
    [Fact]
    public void PageRequest_Of_ClampsPageToMinimumOne()
    {
        var req = PageRequest.Of(0, 20);
        Assert.Equal(1, req.Page);
    }

    [Fact]
    public void PageRequest_Of_ClampsPageSizeToMax()
    {
        var req = PageRequest.Of(1, 500);
        Assert.Equal(PageRequest.MaxPageSize, req.PageSize);
    }

    [Fact]
    public void PageRequest_Skip_IsCorrect()
    {
        var req = PageRequest.Of(3, 20);
        Assert.Equal(40, req.Skip);
    }

    [Fact]
    public void PagedResult_TotalPages_RoundsUp()
    {
        var result = PagedResult<string>.From([], 21, PageRequest.Of(1, 20));
        Assert.Equal(2, result.TotalPages);
    }

    [Fact]
    public void PagedResult_EmptyCollection_HasNoNextPage()
    {
        var result = PagedResult<string>.From([], 0, PageRequest.Of(1, 20));
        Assert.False(result.HasNextPage);
        Assert.False(result.HasPreviousPage);
    }

    [Fact]
    public void PagedResult_LastPage_HasNoPreviousPage_WhenPageOne()
    {
        var result = PagedResult<string>.From(["a"], 1, PageRequest.Of(1, 20));
        Assert.False(result.HasPreviousPage);
        Assert.False(result.HasNextPage);
    }

    [Fact]
    public void PagedResult_MiddlePage_HasBothPrevAndNext()
    {
        var items = Enumerable.Range(1, 20).Select(i => i.ToString()).ToList();
        var result = PagedResult<string>.From(items, 100, PageRequest.Of(2, 20));
        Assert.True(result.HasPreviousPage);
        Assert.True(result.HasNextPage);
    }
}
