// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #7354 (D18-H4) — «Від учнів · Оренда» is the HOST's switch inside «Оплати»: rent is the studio's money as a landlord, so a Teacher's own cell keeps its single view.
public sealed class RentLedgerPolicyTests
{
    private static FeedGroupDescriptor PaymentsOf(params string[] roles) =>
        FeedGroupPolicy.Resolve(roles).Single(d => d.Id == FeedGroupPolicy.PaymentsId);

    [Fact]
    public void HostPaymentsCell_CarriesStudentsFirst_ThenRent()
    {
        var views = PaymentsOf(FlowOSRoles.Host).SubViews!;

        Assert.Equal([FeedGroupPolicy.ViewStudents, FeedGroupPolicy.ViewRent], views.Select(v => v.ViewId));
        Assert.Equal([FeedRole.Payments, FeedRole.RentLedger], views.Select(v => v.Role));
    }

    [Fact]
    public void TeacherPaymentsCell_HasNoSwitch()
    {
        var cell = PaymentsOf(FlowOSRoles.Teacher);

        Assert.Null(cell.SubViews);
        Assert.Equal(FeedRole.Payments, cell.Role);
    }
}
