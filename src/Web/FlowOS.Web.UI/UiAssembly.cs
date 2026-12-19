// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.UI;

// The marker the host hands to the Router's AdditionalAssemblies (net11 1.6, #11830): a page declared in this assembly is routable from any host that lists it.
public static class UiAssembly
{
    public static System.Reflection.Assembly Assembly => typeof(UiAssembly).Assembly;
}
