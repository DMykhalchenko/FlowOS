// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

/// <summary>#14073 — the app is in front again, for a shared view whose facts may have changed meanwhile (a seat offered from the queue). The web has none.</summary>
public interface IDeviceReturn
{
    event Action? InFront;
}
