using System.Globalization;
using System.Runtime.CompilerServices;

namespace FlowOS.Tests.Component;

// #3717 — the suite renders localized copy under the AMBIENT process culture, and assertions were
// written against the English resource values. On any Ukrainian/Russian-locale host every one of those
// assertions fails — 147 of 1367, measured, with a same-assembly/same-commit control that changed
// nothing but LANG — while CI stays green because its own host happens to be English. That made this
// suite's verdict depend on who ran it, not on the code.
//
// A ModuleInitializer runs exactly once, before any test executes, regardless of which test class or
// base type is involved — the single point that covers every test in this assembly, not just the ones
// deriving from FlowOSTestContext (MembershipsFeedSourceTests/OrdersFeedSourceTests resolve their own
// IStringLocalizer directly and never touch that base class at all).
//
// Both CurrentCulture/CurrentUICulture AND the Default* statics are set: xUnit can run collections on
// worker threads it creates AFTER this initializer runs, and only DefaultThreadCurrentCulture /
// DefaultThreadCurrentUICulture propagate automatically to a thread that did not exist yet when this ran.
internal static class TestCultureInitializer
{
    [ModuleInitializer]
    public static void Initialize()
    {
        var culture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}
