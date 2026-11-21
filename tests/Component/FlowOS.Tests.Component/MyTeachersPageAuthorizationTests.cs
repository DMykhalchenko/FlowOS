// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Pages.Student;
using Microsoft.AspNetCore.Authorization;

namespace FlowOS.Tests.Component;

// #11074 — «Мої викладачі» is for a signed-in person: an anonymous visitor is sent to sign in, never shown an empty list. There is no fallback authorization policy,
// so the attribute on the page is the whole gate.
public sealed class MyTeachersPageAuthorizationTests
{
    [Fact]
    public void ThePageRequiresASignedInPerson()
    {
        Assert.NotEmpty(typeof(MyTeachersPage).GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true));
    }

    [Fact]
    public void TheControl_APageKnownToBePublicCarriesNoSuchAttribute()
    {
        Assert.Empty(typeof(MyTeachersPageAuthorizationTests).GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true));
    }
}
