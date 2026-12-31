// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Settings;

namespace FlowOS.App.PlatformServices;

// A platform the app has no push on.
internal sealed class NoNotificationPermission : IShellNotificationPermission
{
    public DevicePushState Read() => DevicePushState.Unsupported;

    public Task AskAsync() => Task.CompletedTask;
}
