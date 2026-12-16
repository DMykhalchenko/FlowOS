// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Apps;

public static class AppReviewRule
{
    // The screen names its key by this answer before the developer presses it.
    public static bool NeedsReview(AppVisibility visibility, IReadOnlyCollection<AppScope> scopes) =>
        visibility == AppVisibility.Public || scopes.Contains(AppScope.ClientReadFull);
}
