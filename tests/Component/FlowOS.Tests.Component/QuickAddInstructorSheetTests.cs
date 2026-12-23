// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #7652 layer 4 (board FormsFieldMissing) — the key of the quick-add sheet stays active; an empty name shows its error and creates nothing.
public sealed class QuickAddInstructorSheetTests : FlowOSTestContext
{
    [Fact]
    public void AddWithNoName_ShowsTheErrorUnderTheField_AndCreatesNothing()
    {
        var client = Substitute.For<IStudioInstructorClient>();
        Services.AddSingleton(client);

        var cut = Render<QuickAddInstructorSheet>(p => p.Add(c => c.TenantId, new TenantId(Guid.NewGuid())));

        Assert.False(cut.Find(".qa-btn").HasAttribute("disabled"));
        Assert.Empty(cut.FindAll(".lf-msg"));

        cut.Find(".qa-btn").Click();

        Assert.Single(cut.FindAll(".lf-msg"));
        client.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default, default);
    }
}
