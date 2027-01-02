// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Settings;

namespace FlowOS.Web.Components;

/// <summary>#14073 — what the device says about notices, for a shared view that only names it (board EventQueue). It never asks.</summary>
public interface IDevicePush
{
    DevicePushState Read();
}
