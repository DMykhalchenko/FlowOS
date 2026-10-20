// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Places;

// The answer to «how far» when it is a place and not a number: «у будівлі» / «у дворі». Persisted by NAME; a new value goes at the end.
public enum PlaceNearbyPlace
{
    InBuilding = 1,
    InYard = 2,
}
