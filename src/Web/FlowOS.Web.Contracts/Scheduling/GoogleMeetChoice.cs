// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Integrations;

namespace FlowOS.Web.Scheduling;

// DEC-406 (#10259) — whether the wizard offers «Google Meet» beside «Своє посилання» for an online class, decided by the page: Hidden when the release
// flag is off, Unavailable when the person has no Google connection (the choice is drawn disabled with the reason), Available when they do.
public enum GoogleMeetChoice
{
    Hidden,
    Unavailable,
    Available,
}
