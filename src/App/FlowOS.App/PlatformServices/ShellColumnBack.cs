// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.PlatformServices;

// The column of the dock («Дії», «Фільтр») and a sheet the page opened over itself (the templates of a conversation, #13892) are no steps of the history: the web view would answer
// «back» by leaving the page under them. So they are asked before the web view (#13874).
public sealed class ShellColumnBack : ShellBack;
