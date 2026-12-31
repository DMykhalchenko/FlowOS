// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

/// <summary>What the host of a shared page does about a failed read or write before the page says it (#13892): the app ends a spent session and opens on the web what only the web draws.
/// True when it was dealt with and the page draws nothing. The web cascades none.</summary>
public delegate bool ScreenFailure(Exception failure);
