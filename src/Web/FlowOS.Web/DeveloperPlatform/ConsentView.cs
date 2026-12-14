// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Web.DeveloperPlatform;

public sealed record ConsentView(
    string AppName, string DeveloperName, string ReturnHost,
    IReadOnlyList<AppScope> Scopes, IReadOnlyList<ConsentViewSpace> Spaces);
