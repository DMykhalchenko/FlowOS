// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Pages.Student;
using Microsoft.AspNetCore.Authorization;

namespace FlowOS.Tests.Component;

// #11061 — the page of a person's own payments is for a signed-in person: an anonymous visitor is sent to sign in, never told «no payments». There is no fallback authorization policy,
// so the attribute on the page is the whole gate; the sibling pages of Student/ carry it the same way.
public sealed class MyPaymentsPageAuthorizationTests
{
    [Fact]
    public void ThePageRequiresASignedInPerson()
    {
        Assert.NotEmpty(typeof(MyPaymentsPage).GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true));
    }

    [Fact]
    public void TheControl_APageKnownToBePublicCarriesNoSuchAttribute()
    {
        // The positive half of the check above: the reflection can answer «no» for a type that really has none.
        Assert.Empty(typeof(MyPaymentsPageAuthorizationTests).GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true));
    }
}
