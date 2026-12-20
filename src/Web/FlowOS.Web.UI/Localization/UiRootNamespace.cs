// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Localization;

// The localizer builds a resource's name from the marker's assembly name unless this says otherwise, and the library's assembly is
// FlowOS.Web.UI while its resources are embedded as FlowOS.Web.Resources.Localization.* — without it every key comes back as itself (#11831).
[assembly: RootNamespace("FlowOS.Web")]
