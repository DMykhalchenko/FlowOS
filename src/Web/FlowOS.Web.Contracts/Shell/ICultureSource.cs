// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Shell;

// net11 Л2 — where the page's language is read from and where a person's choice is kept. The web answers with the request-localization
// chain and a cookie; a native shell will answer with the device language and a saved choice. `<html lang>` and the language switcher
// ask this, so neither names a cookie.
public interface ICultureSource
{
    // The two-letter language of the culture in force now, the value `<html lang>` carries.
    string Language { get; }

    // Keeps a person's choice of a supported culture so the next request or launch starts in it.
    void Remember(string culture);
}
