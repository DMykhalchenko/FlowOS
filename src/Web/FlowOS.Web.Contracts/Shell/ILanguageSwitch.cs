// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Shell;

// net11 Л3 — a host that changes the language on the spot instead of by a form post to /culture/set (the web, which sets the cookie and the user's claim on the server).
// The native shell registers it: the language switchers then call it and the shell keeps the choice and reloads its root. Where nothing is registered, the form is the way.
public interface ILanguageSwitch
{
    Task SwitchAsync(string culture);
}
