// SPDX-License-Identifier: Apache-2.0

namespace FlowOS.Web.WhatsNew;

public interface IChangelogSource
{
    ChangelogLoadResult Load();
}
