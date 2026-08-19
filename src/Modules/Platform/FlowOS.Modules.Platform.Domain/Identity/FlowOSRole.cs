// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Modules.Platform.Domain.Identity;

public sealed class FlowOSRole : IdentityRole<Guid>
{
    private FlowOSRole() { }

    public FlowOSRole(string name) : base(name)
    {
        Id = Guid.NewGuid();
    }
}
