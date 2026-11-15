// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.SEO;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class PublicClassActivityLastOpenedTests
{
    private static readonly Guid Space = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    private static readonly DateTimeOffset Start = new(2026, 11, 20, 18, 0, 0, TimeSpan.Zero);

    private static PublicSlotDto Slot(Guid? tenant, DateTimeOffset? opened) =>
        new(Guid.NewGuid(), tenant, "Йога", Start, Start.AddHours(1), 10, null, null, null, BookingOpenedAtUtc: opened);

    [Fact]
    public void LastOpened_IsTheNewestBookingOpenedOfTheSpace()
    {
        var older = new DateTimeOffset(2026, 11, 10, 9, 0, 0, TimeSpan.Zero);
        var newer = new DateTimeOffset(2026, 11, 12, 11, 5, 18, TimeSpan.Zero);

        var activity = PublicClassActivityReader.From([Slot(Space, older), Slot(Space, newer), Slot(Space, null), Slot(Other, older.AddDays(-3))]);

        Assert.Equal(newer, activity.LastOpened(Space));
        Assert.Equal(older.AddDays(-3), activity.LastOpened(Other));
    }

    [Fact]
    public void LastOpened_IsNullWhenNoClassCarriesTheFact()
    {
        var activity = PublicClassActivityReader.From([Slot(Space, null)]);

        Assert.True(activity.HasTenant(Space));
        Assert.Null(activity.LastOpened(Space));
    }
}
