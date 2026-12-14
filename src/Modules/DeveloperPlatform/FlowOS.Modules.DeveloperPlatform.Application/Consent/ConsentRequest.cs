// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Consent;

// What an app sent to the consent page (ADR-0028 §3). Asked: the scopes it named, empty when it named none.
public sealed record ConsentRequest(
    Guid ClientId, string RedirectUri, string CodeChallenge, IReadOnlyCollection<AppScope> Asked);
