// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #14117 — which dates of a series the sheet of the app is given.
public sealed class ClassSeriesDatesTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 12, 17, 0, 0, TimeSpan.Zero);

    private readonly ISeriesDatesClient _dates = Substitute.For<ISeriesDatesClient>();
    private readonly Guid _slot = Guid.NewGuid();

    private static SeriesDateRow Row(Guid slot, int week) => new(slot, Start.AddDays(7 * week), Start.AddDays(7 * week).AddHours(1), 5);

    private Task<IReadOnlyList<SeriesDateRow>?> ReadAsync(bool booked, bool flag = true) =>
        new ClassSeriesDates(_dates, flag ? new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeek) : new OffReleaseFlagGate(), NullLogger<ClassSeriesDates>.Instance)
            .ReadAsync(_slot, booked, CancellationToken.None);

    private void Answer(params SeriesDateRow[] rows) => _dates.GetAsync(_slot, Arg.Any<CancellationToken>()).Returns(rows);

    [Fact]
    public async Task TheDateThePersonHolds_IsOfferedOnlyToOneWhoHasNotBookedIt()
    {
        var other = Row(Guid.NewGuid(), 1);
        Answer(Row(_slot, 0), other);

        Assert.Equal(other, Assert.Single((await ReadAsync(booked: true))!));
        Assert.Equal(2, (await ReadAsync(booked: false))!.Count);
    }

    [Fact]
    public async Task WithNoOtherDate_ThereIsNothing()
    {
        Answer(Row(_slot, 0));
        Assert.Null(await ReadAsync(booked: false));

        Answer();
        Assert.Null(await ReadAsync(booked: true));
    }

    [Fact]
    public async Task WithTheFlagOff_NothingIsRead()
    {
        Answer(Row(Guid.NewGuid(), 1));

        Assert.Null(await ReadAsync(booked: false, flag: false));
        await _dates.DidNotReceiveWithAnyArgs().GetAsync(default, default);
    }

    [Fact]
    public async Task ARead_ThatFails_LeavesTheClassWithoutTheLink()
    {
        _dates.GetAsync(default, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("x"));

        Assert.Null(await ReadAsync(booked: false));
    }
}
