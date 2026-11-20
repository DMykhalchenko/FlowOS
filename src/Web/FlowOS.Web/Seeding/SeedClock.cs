// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Seeding;

// D3 of FlowOS#11048 — a stand state's dates are relative to TODAY, and today comes from the clock the host was built with, never from a direct wall-clock read: a state that reads the
// system clock itself cannot be held still by a test (TIME-003), and the catalogue's guard refuses it. A host without a registered TimeProvider falls back to the system one.
internal static class SeedClock
{
    public static DateTimeOffset Now(IServiceProvider services) => (services.GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System).GetUtcNow();
}
