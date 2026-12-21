// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.CRM;

// What the «Учні» table says about one person's attendance (#8286, DEC-277 D27-S3): the first visit, the latest
// one and how many classes they were Present at. A person who has never visited has NO summary — the table
// leaves the cells empty rather than printing a zero it did not measure.
public sealed record ClientVisitSummary(DateTimeOffset FirstVisitUtc, DateTimeOffset LastVisitUtc, int Visits);
