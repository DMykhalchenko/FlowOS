// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// #7415 — the three formats of the board's «Формат» row. They are not SessionFormat (Individual/Group): the request sheet's
// «У залі / Онлайн / Байдуже» is a venue preference and travels in the note (owner, #7415).
public enum SessionRequestFormat
{
    Hall,
    Online,
    Any,
}
