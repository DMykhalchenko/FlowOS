// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.AirAlarm;

namespace FlowOS.Modules.Integrations.Infrastructure.AirAlarm;

public sealed class AirAlarmOptions
{
    public const string SectionName = "Integrations:AirAlarm";

    /// <summary>Which adapter is read: exactly one, never two (owner 2026-11-14). A name no registered adapter answers to reads nothing.</summary>
    public string ActiveSource { get; set; } = AlertsInUaSource.ProviderName;

    /// <summary>One platform poll. The provider's limit is 8–10 requests a minute soft and 12 hard; 15 s is four a minute.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>How often the consumer reconciles the classes with the alarm state (owner 2026-11-14: once a minute).</summary>
    public TimeSpan ConsumerInterval { get; set; } = TimeSpan.FromMinutes(1);

    public AlertsInUaOptions AlertsInUa { get; set; } = new();
}

public sealed class AlertsInUaOptions
{
    public string BaseAddress { get; set; } = "https://api.alerts.in.ua";

    /// <summary>The owner's personal token, from the platform's secret store (an environment variable on the stand). Never in a tracked file, never logged, never in a URL.</summary>
    public string Token { get; set; } = string.Empty;
}
