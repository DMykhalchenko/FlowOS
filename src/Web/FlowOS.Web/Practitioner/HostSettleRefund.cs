// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Practitioner;

// #11670 — what became of «Повернути» and how much went back on this press: the payment's own amount is not it once a part was returned earlier.
public sealed record HostSettleRefund(HostSettleRefundResult Result, long ReturnedKopecks);
