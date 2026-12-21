// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Overview;

// D25-O2: the period of the overview, drawn in the owner's time zone. Persisted nowhere; a switch of the segment on the page.
public enum OverviewPeriod
{
    Week = 1,
    Month = 2,
    Quarter = 3,
}
