// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;

namespace FlowOS.Web.Feed;

// The DTOs carry the ClassFormat as its NAME so no consumer needs Scheduling.Domain; a name this build does not know — and a number, which Enum.TryParse would accept — reads
// as in-person, the row's default.
internal static class ClassFormatName
{
    internal static ClassFormat Parse(string name) =>
        Enum.GetNames<ClassFormat>().Contains(name) ? Enum.Parse<ClassFormat>(name) : ClassFormat.InPerson;
}
