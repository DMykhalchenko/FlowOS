// The one fixture that needs a REAL namespace: the guard's "allowed" test is decided by Type.Namespace, and a
// nested type's Namespace is its enclosing namespace, not its enclosing class — so it cannot live inside
// PlatformAdminReadPathGuardTests' fixture container. The namespace below carries the marker the guard looks for.
namespace FlowOS.Tests.Architecture.Platform.ReadPathFixtures.Inside.Application.PlatformAdmin;

internal sealed class AllowedReader(GuardFixtures.ICrossTenantThings things)
{
    public GuardFixtures.ICrossTenantThings Things { get; } = things;
}
