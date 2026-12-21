// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Leasing;

// Which party of a host lease is reading its detail sheet (#5953). NOT persisted anywhere — it is a
// presentation fact about the viewer, derived from which feed cell the row came from, so it carries no
// ordinal discipline and no storage concern.
//
// It exists because one lease has two legitimate readers with disjoint next-moves: the studio may withdraw
// or end, the grantee may accept or decline, and each set is refused for the other party by the aggregate
// and its handlers (DEC-032/DEC-098). The sheet asks the domain either way; this only says which question
// to ask.
public enum HostLeaseSide
{
    // The granting studio — «Оренда» (host facet). The default, because that is the side the sheet was
    // written for (#4646).
    Landlord,

    // The practitioner the hall was offered to — «Оренда приміщень» (teacher facet).
    Grantee,
}
