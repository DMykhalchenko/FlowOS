// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Leasing;

// What happens to the classes a teacher made inside a rented window when the rental is cancelled (DEC-236 item 2): one choice for ALL of them.
public enum RentalCancellationClassChoice
{
    // The ordinary cancellation of each class (the participants are told and refunded by the paths that already exist).
    CancelClasses = 0,

    // The classes stay, online, on the teacher's link (MoveOnline); the participants may leave with a full refund (#7385).
    MoveOnline = 1,
}
