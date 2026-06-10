using FlowOS.Tools.GitHub.Notifications;

namespace FlowOS.Tools.GitHub.Tests.Notifications;

public sealed class NotificationMessagesTests
{
    [Fact]
    public void CiResult_Pass_IsNormalUrgency_AndSummarisesCounts()
    {
        var n = NotificationMessages.CiResult(908, passed: 142, failed: 0, success: true);

        Assert.Contains("PR #908", n.Title);
        Assert.Contains("PASSED", n.Title);
        Assert.Contains("142 passed", n.Body);
        Assert.Equal(NotificationUrgency.Normal, n.Urgency);
    }

    [Fact]
    public void CiResult_Fail_IsCriticalUrgency()
    {
        var n = NotificationMessages.CiResult(908, passed: 139, failed: 3, success: false);

        Assert.Contains("FAILED", n.Title);
        Assert.Contains("3 failed", n.Body);
        Assert.Equal(NotificationUrgency.Critical, n.Urgency);
    }

    [Fact]
    public void DeployResult_Success_CarriesEnvVersionAndIsNormal()
    {
        var n = NotificationMessages.DeployResult("local", "1.2.3", success: true, detail: "healthy");

        Assert.Contains("local", n.Title);
        Assert.Contains("1.2.3", n.Body);
        Assert.Contains("healthy", n.Body);
        Assert.Equal(NotificationUrgency.Normal, n.Urgency);
    }

    [Fact]
    public void DeployResult_Failure_IsCritical_AndShowsReason()
    {
        var n = NotificationMessages.DeployResult("staging", version: "", success: false, detail: "health failed");

        Assert.Contains("staging", n.Title);
        Assert.Contains("health failed", n.Body);
        Assert.Equal(NotificationUrgency.Critical, n.Urgency);
    }

    [Fact]
    public void PrOpened_CarriesNumberAndUrl()
    {
        var n = NotificationMessages.PrOpened(910, "https://github.com/o/r/pull/910");

        Assert.Contains("PR #910", n.Title);
        Assert.Contains("pull/910", n.Body);
    }
}
