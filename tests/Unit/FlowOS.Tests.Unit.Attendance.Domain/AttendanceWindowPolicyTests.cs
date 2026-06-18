using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

public sealed class AttendanceWindowPolicyTests
{
    private static readonly DateTimeOffset SessionStart = new(2026, 1, 10, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Default_HasExpectedConstants()
    {
        Assert.Equal(TimeSpan.FromMinutes(15), AttendanceWindowPolicy.Default.NoShowWindowDuration);
        Assert.Equal(3, AttendanceWindowPolicy.Default.RepeatedNoShowThreshold);
    }

    [Fact]
    public void IsNoShowRecordingAllowed_BeforeWindowExpires_ReturnsFalse()
    {
        var policy = AttendanceWindowPolicy.Default;
        var beforeWindow = SessionStart.AddMinutes(14);

        Assert.False(policy.IsNoShowRecordingAllowed(SessionStart, beforeWindow));
    }

    [Fact]
    public void IsNoShowRecordingAllowed_ExactlyAtWindowBoundary_ReturnsTrue()
    {
        var policy = AttendanceWindowPolicy.Default;
        var atBoundary = SessionStart + AttendanceWindowPolicy.Default.NoShowWindowDuration;

        Assert.True(policy.IsNoShowRecordingAllowed(SessionStart, atBoundary));
    }

    [Fact]
    public void IsNoShowRecordingAllowed_AfterWindowExpires_ReturnsTrue()
    {
        var policy = AttendanceWindowPolicy.Default;
        var afterWindow = SessionStart.AddHours(1);

        Assert.True(policy.IsNoShowRecordingAllowed(SessionStart, afterWindow));
    }

    [Fact]
    public void Constructor_NegativeWindow_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AttendanceWindowPolicy(TimeSpan.FromMinutes(-1), 3));
    }

    [Fact]
    public void Constructor_ZeroThreshold_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AttendanceWindowPolicy(TimeSpan.FromMinutes(15), 0));
    }

    [Fact]
    public void ZeroWindowDuration_AllowsImmediateRecording()
    {
        var policy = new AttendanceWindowPolicy(TimeSpan.Zero, 1);

        Assert.True(policy.IsNoShowRecordingAllowed(SessionStart, SessionStart));
    }
}
