// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// #7347 — the switch of the alarm transfer sweep. Bound from the "AlarmTransfer" config section. Enabled defaults to FALSE: moving a class is user-visible, and
// nothing raises an alarm until its source exists (#7348), so it ships dark and is enabled deliberately per environment.
public sealed class AlarmTransferOptions
{
    public const string SectionName = "AlarmTransfer";

    public bool Enabled { get; set; }

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMinutes(1);
}
