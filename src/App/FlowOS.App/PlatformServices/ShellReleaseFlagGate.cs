// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;

namespace FlowOS.App.PlatformServices;

// The UI library injects IReleaseFlagGate (landing, partners, developer pages), and the shell has no configuration to read a flag from. A release flag is dark until
// something turns it on (docs/process/feature-flags.md), and nothing in the shell does, so every flag answers off: unfinished behaviour stays out of the app.
internal sealed class ShellReleaseFlagGate : IReleaseFlagGate
{
    public bool IsEnabled(ReleaseFlag flag) => false;
}
