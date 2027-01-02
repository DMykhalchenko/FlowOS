// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

/// <summary>
/// #14113 — a person is back from the payment page and the server has no payment yet: either the bank's word is on its way, or nothing was paid. The server cannot tell the two apart,
/// so it is asked a few more times, and then the way to pay is offered again.
/// </summary>
internal static class PaymentWait
{
    public const int Looks = 5;

    public static readonly TimeSpan Pause = TimeSpan.FromSeconds(2);
}
