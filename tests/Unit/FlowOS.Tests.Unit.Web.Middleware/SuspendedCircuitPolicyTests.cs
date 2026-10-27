using FlowOS.Web.Circuits;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// DEC-296 item 4 (#7540) — what a suspended space's circuit may do: look everywhere the middleware let it open, act
// only on the tariff page.
public sealed class SuspendedCircuitPolicyTests
{
    [Theory]
    [InlineData("DispatchBrowserEvent")]
    [InlineData("BeginInvokeDotNetFromJS")]
    public void ABrowserAction_IsAUserAction(string method) =>
        Assert.True(SuspendedCircuitPolicy.IsUserAction(method));

    [Theory]
    [InlineData("OnRenderCompleted")]
    [InlineData("EndInvokeJSFromDotNet")]
    [InlineData("OnLocationChanged")]
    [InlineData("StartCircuit")]
    [InlineData("ConnectCircuit")]
    public void TheCircuitWorking_IsNotAUserAction(string method) =>
        Assert.False(SuspendedCircuitPolicy.IsUserAction(method));

    [Theory]
    [InlineData("/admin/settings/billing/plans", true)]
    [InlineData("/admin/settings/billing/plans/", true)]
    [InlineData("/Admin/Settings/Billing/Plans", true)]
    [InlineData("/me/feed", false)]
    [InlineData("/admin/settings", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyTheTariffPage_MayAct(string? path, bool expected) =>
        Assert.Equal(expected, SuspendedCircuitPolicy.MayAct(path));

    [Fact]
    public void StartCircuit_AnnouncesThePath_FromItsSecondArgument()
    {
        var path = SuspendedCircuitPolicy.PathAnnounced("StartCircuit", ["http://localhost/", "http://localhost/me/feed?group=studio", "state"]);

        Assert.Equal("/me/feed", path);
    }

    [Fact]
    public void OnLocationChanged_AnnouncesThePath_FromItsFirstArgument()
    {
        var path = SuspendedCircuitPolicy.PathAnnounced("OnLocationChanged", ["http://localhost/admin/settings/billing/plans#top", null, false]);

        Assert.Equal("/admin/settings/billing/plans", path);
    }

    [Fact]
    public void AnyOtherMethod_AnnouncesNothing() =>
        Assert.Null(SuspendedCircuitPolicy.PathAnnounced("DispatchBrowserEvent", ["http://localhost/me/feed"]));

    [Fact]
    public void ARelativeUri_KeepsItsPathWithoutTheQuery() =>
        Assert.Equal("/admin/crm", SuspendedCircuitPolicy.PathAnnounced("OnLocationChanged", ["/admin/crm?x=1"]));
}
