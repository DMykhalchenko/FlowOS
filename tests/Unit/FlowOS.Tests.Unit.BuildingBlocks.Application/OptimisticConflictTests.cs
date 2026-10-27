// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Concurrency;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public sealed class OptimisticConflictTests
{
    private const string Code = "thing.conflict";

    [Fact]
    public async Task RunAsync_RunsAgainAfterOneConflict()
    {
        var calls = 0;

        var result = await OptimisticConflict.RunAsync(Code, () =>
        {
            calls++;
            return calls == 1 ? throw new InvalidOperationException(Code) : Task.FromResult(calls);
        });

        Assert.Equal(2, result);
    }

    [Fact]
    public async Task RunAsync_RethrowsTheSameCodeAfterTheBoundedAttempts()
    {
        var calls = 0;

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => OptimisticConflict.RunAsync<int>(Code, () =>
        {
            calls++;
            throw new InvalidOperationException(Code);
        }));

        Assert.Equal(Code, thrown.Message);
        Assert.Equal(OptimisticConflict.MaxAttempts, calls);
    }

    [Fact]
    public async Task RunAsync_DoesNotRetryAnotherError()
    {
        var calls = 0;

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => OptimisticConflict.RunAsync<int>(Code, () =>
        {
            calls++;
            throw new InvalidOperationException("other.error");
        }));

        Assert.Equal("other.error", thrown.Message);
        Assert.Equal(1, calls);
    }
}
