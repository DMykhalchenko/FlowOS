// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Web.Notifications.ActionItems;
using Xunit;

namespace FlowOS.Tests.Component;

// #11449 (F4) — the student's own unpaid bookings stand in «Потребує дії» by the same keys as the stored rows, not after all of them.
public sealed class ActionRowOrderTests
{
    private static readonly DateTimeOffset T = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    private static ActionItemRow Row(string title, DateTimeOffset? deadline, DateTimeOffset? classStart) =>
        new(new ActionItemDto(
            Guid.NewGuid(), ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, Guid.NewGuid(), deadline, T, classStart,
            ActionItemStatus.Open, null, ForSpace: false, TenantId: null), title, Guid.NewGuid());

    [Fact]
    public void AnOwnRowWithAnEarlierDeadline_StandsAboveALaterStoredRow()
    {
        var stored = new[] { Row("stored early", T.AddDays(1), null), Row("stored late", T.AddDays(9), null) };
        var own = new[] { Row("own", T.AddDays(3), T.AddDays(4)) };

        var merged = ActionRowOrder.Merge(stored, own);

        Assert.Equal(["stored early", "own", "stored late"], merged.Select(r => r.Title));
    }

    [Fact]
    public void OnATie_TheStoredRowStaysFirst_AndARowWithNoDeadlineWaitsAfterEveryDatedOne()
    {
        var stored = new[] { Row("stored tie", T.AddDays(2), T.AddDays(5)), Row("stored undated", null, null) };
        var own = new[] { Row("own undated", null, null), Row("own tie", T.AddDays(2), T.AddDays(5)) };

        var merged = ActionRowOrder.Merge(stored, own);

        Assert.Equal(["stored tie", "own tie", "stored undated", "own undated"], merged.Select(r => r.Title));
    }

    [Fact]
    public void WithNoOwnRow_TheStoredRowsAreReturnedAsTheyCame()
    {
        var stored = new[] { Row("b", T.AddDays(5), null), Row("a", T.AddDays(1), null) };

        Assert.Same(stored, ActionRowOrder.Merge(stored, []));
    }
}
