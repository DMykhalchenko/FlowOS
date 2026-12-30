// SPDX-License-Identifier: Apache-2.0
/* global DotNet, document, window -- the JS interop object blazor.webview.js defines on the page */
// The shell's theme script: the functions the theme switch of the library calls (the web's are in the host's theme.js). The page is painted here and at once; the choice is
// kept natively (ShellThemePreference.cs), because the bars of the system follow it too.
window.flowosTheme = {
    get: function () {
        return document.documentElement.dataset.theme || 'light';
    },
    set: function (theme) {
        document.documentElement.dataset.theme = theme;
        return DotNet.invokeMethodAsync('FlowOS.App', 'SetTheme', theme);
    }
};
