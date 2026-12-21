// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// What an author's row in «Календар» is: a request the studio has not answered, or her own unsent draft of one (DEC-373).
public enum MyRequestKind
{
    Pending,
    Draft,
}
