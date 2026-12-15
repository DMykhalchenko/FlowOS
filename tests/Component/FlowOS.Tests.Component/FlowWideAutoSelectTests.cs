// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X98 (#12978): from 1024 px a list page with a panel on the right picks its first row when nothing is picked; a phone is left alone.
public sealed class FlowWideAutoSelectTests : FlowOSTestContext
{
    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    [Fact]
    public void OnAWideScreen_NothingPicked_TheFirstRowIsPicked_ByReplacingTheAddress()
    {
        JSInterop.Setup<bool>("flowosIsNarrow").SetResult(false);

        Render<FlowWideAutoSelect>(p => p.Add(x => x.Query, "payment").Add(x => x.FirstId, "abc").Add(x => x.Picked, false));

        Assert.EndsWith("?payment=abc", Nav.Uri);
    }

    [Fact]
    public void OnAPhone_NothingIsPicked()
    {
        JSInterop.Setup<bool>("flowosIsNarrow").SetResult(true);

        Render<FlowWideAutoSelect>(p => p.Add(x => x.Query, "payment").Add(x => x.FirstId, "abc").Add(x => x.Picked, false));

        Assert.DoesNotContain("payment=", Nav.Uri);
    }

    [Fact]
    public void ARowAlreadyPicked_OrAnEmptyList_IsLeftAlone()
    {
        JSInterop.Setup<bool>("flowosIsNarrow").SetResult(false);

        Render<FlowWideAutoSelect>(p => p.Add(x => x.Query, "payment").Add(x => x.FirstId, "abc").Add(x => x.Picked, true));
        Render<FlowWideAutoSelect>(p => p.Add(x => x.Query, "payment").Add(x => x.FirstId, (string?)null).Add(x => x.Picked, false));

        Assert.DoesNotContain("payment=", Nav.Uri);
    }
}
