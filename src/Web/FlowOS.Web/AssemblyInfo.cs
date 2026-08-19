// SPDX-License-Identifier: Apache-2.0
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("FlowOS.Tests.Unit.Web.Middleware")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Unit.Web.Account")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Integration.Web")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Component")]
// #3587 — the scope-isolation guard needs WebApplicationFactory<Program> to capture the REAL
// registered ServiceCollection (registered lifetimes, not type-name suffixes).
[assembly: InternalsVisibleTo("FlowOS.Tests.Architecture")]
