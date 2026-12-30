// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Shell;

namespace FlowOS.App.PlatformServices;

// The shell's answer to the language switchers: keep the choice, put it in force, load the root again. No request is made to a server, so there is no cookie and no claim.
internal sealed class ShellLanguageSwitch(ShellCulture culture) : ILanguageSwitch
{
    public Task SwitchAsync(string choice)
    {
        if (culture.Remember(choice))
            ShellRoot.RequestReload();

        return Task.CompletedTask;
    }
}
