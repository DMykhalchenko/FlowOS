// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Integration.Web;

// One resource key found where a person reads: the token, which detector said so, where in the page (the text of a tag, or
// an attribute of one), and the words around it.
internal sealed record KeyFinding(string Token, string Detector, string Where, string Context)
{
    public override string ToString() => $"«{Token}» — {Detector} — {Where} — …{Context}…";
}
