// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

public interface IIconRegistry
{
    bool TryGet(string name, out SolarIcon icon);
}
