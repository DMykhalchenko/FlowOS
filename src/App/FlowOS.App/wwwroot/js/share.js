// SPDX-License-Identifier: Apache-2.0
/* global DotNet -- the JS interop object blazor.webview.js defines on the page */
// The shell's share module: the file of the name the components import, with the exports the web-only contract lists (copyText, shareOrCopy).
// The work is native (ShellShare.cs): the share sheet of the system, the clipboard as the fallback. Same result strings as the web module.
export async function shareOrCopy(url, title, text) {
    return DotNet.invokeMethodAsync('FlowOS.App', 'ShareOrCopy', url, title ?? null, text ?? null);
}

export async function copyText(text) {
    return DotNet.invokeMethodAsync('FlowOS.App', 'CopyText', text);
}
