using System.Globalization;

namespace FlowOS.Tests.Component;

// Guard for #3779, protecting the pin that closed #3717: this suite asserts against English resource
// values, so without TestCultureInitializer every non-English host fails 156 of 1418 — while CI, whose
// host happens to be English, stays green. The pin landed in #3774 with nothing asserting it still exists.
//
// WHY THIS ASSERTS THE Default* STATICS AND NOT CurrentUICulture. The obvious guard —
// Assert.Equal("en-US", CultureInfo.CurrentUICulture.Name) — passes on an English host EVEN WITH the
// initializer deleted, because that host already is en-US. It would be permanently green on CI and prove
// nothing, which is the same blindness #3717 was filed about. DefaultThreadCurrentCulture and
// DefaultThreadCurrentUICulture are null unless something explicitly assigns them, so asserting them fails
// on ANY host the moment the initializer is gone — English CI included. Verified by removing
// TestCultureInitializer.cs on an English host: this test fails there, the naive one does not.
public sealed class TestCulturePinGuardTests
{
    [Fact]
    public void DefaultThreadCulture_IsPinnedToEnUs()
    {
        Assert.Equal("en-US", CultureInfo.DefaultThreadCurrentCulture?.Name);
        Assert.Equal("en-US", CultureInfo.DefaultThreadCurrentUICulture?.Name);
    }
}
