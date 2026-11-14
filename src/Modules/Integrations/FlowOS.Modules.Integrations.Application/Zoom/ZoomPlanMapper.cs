// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.Zoom;

namespace FlowOS.Modules.Integrations.Application.Zoom;

public static class ZoomPlanMapper
{
    // Zoom's user type: 2 is Licensed; 1 Basic, 4 unassigned and 99 none cannot register participants, so they read as Basic.
    public static ZoomPlan FromZoomType(int zoomUserType) => zoomUserType == 2 ? ZoomPlan.Licensed : ZoomPlan.Basic;
}
