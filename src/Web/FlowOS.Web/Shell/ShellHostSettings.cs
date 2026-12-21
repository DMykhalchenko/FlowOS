// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Telegram;

namespace FlowOS.Web.Shell;

internal sealed class ShellHostSettings(IPlatformTelegramVerificationClient verification) : IShellHostSettings
{
    public bool PhoneVerificationAvailable => verification.IsAvailable;
}
