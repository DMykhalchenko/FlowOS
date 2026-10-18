// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Identity;

namespace FlowOS.Tests.Component;

// #5355 / DEC-122 (channel order reversed by DEC-152) ruling 7 — the door renders its SMS alternative only where a credential exists, so a
// component test of that surface has to say which of the two worlds it is in.
internal sealed class FakeSmsChannelAvailability(bool isConfigured) : ISmsChannelAvailability
{
    public bool IsConfigured { get; } = isConfigured;
}
