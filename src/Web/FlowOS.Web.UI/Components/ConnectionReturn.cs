// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

/// <summary>The network is back (#14129): what could not be read while it was gone is read again. The app cascades it; the web, whose page reloads itself, cascades none.</summary>
public sealed class ConnectionReturn
{
    public event Action? Happened;

    public void Tell() => Happened?.Invoke();
}
