// SPDX-License-Identifier: Apache-2.0
using System.Runtime.CompilerServices;

// What these assemblies could see while the files lived in the host (#11831).
[assembly: InternalsVisibleTo("FlowOS.Web")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Unit.Web.Middleware")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Unit.Web.Account")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Integration.Web")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Integration.Web.Accounts")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Integration.Web.FirstParty")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Integration.Web.Studio")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Component")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Integration.Outbox")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Architecture")]
