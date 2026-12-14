// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Consent;

// Spaces is empty when the person may allow this app for none.
public sealed record ConsentQuestion(
    string AppName, string DeveloperName, int VersionNumber, IReadOnlyList<AppScope> Scopes, IReadOnlyList<ConsentSpace> Spaces);
