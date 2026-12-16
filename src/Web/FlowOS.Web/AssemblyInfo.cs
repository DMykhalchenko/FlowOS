// SPDX-License-Identifier: Apache-2.0
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("FlowOS.Tests.Unit.Web.Middleware")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Unit.Web.Account")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Integration.Web")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Integration.Web.Accounts")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Integration.Web.Studio")]
[assembly: InternalsVisibleTo("FlowOS.Tests.Component")]
// #4629 — PersonalDataProjectionBackfillJobTests drives the real backfill job end-to-end against
// Postgres, so it needs to see the (deliberately internal, Web-composition-root-only) job type.
// #4644 — ClientKindClassificationBackfillJobTests calls its own internal backfill job the same way.
[assembly: InternalsVisibleTo("FlowOS.Tests.Integration.Outbox")]
// #3587 — the scope-isolation guard needs WebApplicationFactory<Program> to capture the REAL
// registered ServiceCollection (registered lifetimes, not type-name suffixes).
[assembly: InternalsVisibleTo("FlowOS.Tests.Architecture")]
