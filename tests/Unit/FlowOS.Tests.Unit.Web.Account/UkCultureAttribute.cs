// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Reflection;
using Xunit.v3;

namespace FlowOS.Tests.Unit.Web.Account;

// The suite runs in en-US; a test that asserts the Ukrainian text an AdminText-backed formatter returns
// pins the UI culture to uk for its own duration only.
[AttributeUsage(AttributeTargets.Method)]
internal sealed class UkCultureAttribute : BeforeAfterTestAttribute
{
    private CultureInfo? _original;

    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        _original = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("uk");
    }

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        if (_original is not null)
        {
            CultureInfo.CurrentUICulture = _original;
        }
    }
}
