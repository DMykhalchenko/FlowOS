// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Messenger.Application.Ports;

namespace FlowOS.Modules.Messenger.Application.Commands;

// Meta v2 L0 (#10247) — an empty Pages list used to be one key for three different situations. Which one is read from the token's own
// permissions: pages_show_list not granted is the person's choice in Meta's dialog; granted with an empty list is a Page held only through
// a business portfolio the person has no access to (meta-integration-v2.md §2). Unreadable stays the old key. Shared by the per-surface
// connect (#3709) and the Facebook Login for Business connect (#10243).
internal static class MetaNoPagesCause
{
    public static async Task<string> ResolveAsync(IMetaOAuthClient oauth, string accessToken, CancellationToken cancellationToken)
    {
        var granted = await oauth.GetGrantedPermissionsAsync(accessToken, cancellationToken);
        return granted switch
        {
            null => CompleteMessengerPageConnectHandler.NoPagesAvailable,
            _ when !granted.Contains("pages_show_list", StringComparer.Ordinal) => CompleteMessengerPageConnectHandler.NoPagesPermissionNotGranted,
            _ => CompleteMessengerPageConnectHandler.NoPagesNoDirectRole,
        };
    }
}
