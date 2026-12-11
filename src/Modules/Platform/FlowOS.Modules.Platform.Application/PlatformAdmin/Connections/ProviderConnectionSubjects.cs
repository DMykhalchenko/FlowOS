// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;

// An audit entry names its subject by a Guid, and a service has none: one fixed id per service, so the checks of one service are found
// together in the audit log. The values are the identity of a row in a log — never change one.
public static class ProviderConnectionSubjects
{
    public static Guid IdOf(ConnectionCheckTarget target) => target switch
    {
        ConnectionCheckTarget.Monobank => new Guid("5a1f0002-0000-4000-8000-000000000001"),
        ConnectionCheckTarget.Sms => new Guid("5a1f0002-0000-4000-8000-000000000002"),
        ConnectionCheckTarget.Telegram => new Guid("5a1f0002-0000-4000-8000-000000000003"),
        _ => throw new ArgumentOutOfRangeException(nameof(target), target, null),
    };
}
