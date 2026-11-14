// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.Enums;

/// <summary>
/// How a space gets its air-alarm signal (board AlarmSource: «Карта тривог» / «Лише вручну»). Persisted by ordinal: append only.
/// A space with no stored choice is <see cref="Map"/> — the default of the row «Київ · карта тривог».
/// </summary>
public enum SpaceAlarmSourceMode
{
    /// <summary>The alarm and its all-clear for the space's region arrive from the platform's source on their own.</summary>
    Map = 0,

    /// <summary>Only the owner or an administrator of the space announces an alarm and its all-clear.</summary>
    Manual = 1,
}
