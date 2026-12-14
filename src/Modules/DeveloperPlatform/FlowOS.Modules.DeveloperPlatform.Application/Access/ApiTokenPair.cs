// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Access;

public sealed record ApiTokenPair(string AccessToken, string RefreshToken, IReadOnlyList<AppScope> Scopes)
{
    public override string ToString() => "***";
}
