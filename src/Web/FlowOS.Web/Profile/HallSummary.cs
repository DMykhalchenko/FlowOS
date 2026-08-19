// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Profile;

// A host studio's hall on the profile hero — name + capacity, rendered as a chip
// («<b>name</b> · N місць»). Sourced from Scheduling's GetHallsQuery for the host's tenant.
public sealed record HallSummary(Guid Id, string Name, int Capacity);
