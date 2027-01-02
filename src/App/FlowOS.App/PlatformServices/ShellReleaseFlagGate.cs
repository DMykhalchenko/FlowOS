// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;

namespace FlowOS.App.PlatformServices;

// The UI library injects IReleaseFlagGate, and the shell has no configuration to read a flag from: unfinished behaviour stays out of the app, so a flag answers off. What is
// finished and ratified for the phone is named here, or the app keeps drawing what the web has already replaced (#13954).
internal sealed class ShellReleaseFlagGate : IReleaseFlagGate
{
    // D52-K22: the main action in the dock's fourth slot and the filter as chips, in place of the «Дії» key and its column.
    // D52-K25 (#14041): the mark that opens «Чим допомогти?», in place of the «?» key.
    public bool IsEnabled(ReleaseFlag flag) => flag == ReleaseFlags.ShellDockPrimaryAction || flag == ReleaseFlags.HelpChoice || (flag == ReleaseFlags.PwaOfflineSnapshot && SavedSchedule);

    // The one flag the app asks the server about (ADR-0031, #14130): it comes with the answer to «who am I», so the site and the app keep the schedule or not together.
    public bool SavedSchedule { get; set; }
}
