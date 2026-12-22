// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Shell;

namespace FlowOS.App.PlatformServices;

// The shell's half of ICultureSource: the language is the one in force, a choice is kept in the app's own store.
internal sealed class ShellCultureSource(ShellCulture culture) : ICultureSource
{
    public string Language => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    public void Remember(string choice) => culture.Remember(choice);
}
