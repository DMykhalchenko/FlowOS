// SPDX-License-Identifier: Apache-2.0
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("FlowOS.Tests.Unit.Messenger.Application")]
// #3864 — MessengerTemplateOptionsValidator stays internal (an implementation detail of the module's
// own wiring, like MessengerWebhookProcessor); its tests live in the matching Infrastructure suite.
[assembly: InternalsVisibleTo("FlowOS.Tests.Unit.Messenger.Infrastructure")]
// #7121 — PlatformMessengerBindingRepository's queries are only meaningful against real Postgres (the
// string-stored status and the filtered indexes), so the Postgres-backed suite constructs it directly.
[assembly: InternalsVisibleTo("FlowOS.Tests.Integration.Outbox")]

namespace FlowOS.Modules.Messenger.Infrastructure;

public sealed class MessengerInfrastructureAssemblyMarker;
