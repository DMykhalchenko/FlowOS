// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Identity;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

// #5355 — options in, bool out, nothing constructed. See ISmsChannelAvailability for why this exists
// rather than the door asking ISmsSender directly.
public sealed class TurboSmsChannelAvailability(IOptions<TurboSmsOptions> options) : ISmsChannelAvailability
{
    public bool IsConfigured => options.Value.IsConfigured;
}
