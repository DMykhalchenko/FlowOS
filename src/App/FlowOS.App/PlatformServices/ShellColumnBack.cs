// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.PlatformServices;

// The column of the dock («Дії», «Фільтр») is no step of the history: the web view would answer «back» by leaving the page under it. So it is asked before the web view (#13874).
public sealed class ShellColumnBack : ShellBack;
