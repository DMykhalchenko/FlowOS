// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Modules.DeveloperPlatform.Application.DeveloperConsole;

public sealed record DeveloperConsoleView(
    DeveloperAccount Account,
    IReadOnlyList<AppRegistration> Apps,
    IReadOnlyList<AppMisconductReport> Reports,
    IReadOnlyList<AppMisconductResponse> Responses);
