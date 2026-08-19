// SPDX-License-Identifier: Apache-2.0
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("FlowOS.Tests.Unit.Messenger.Application")]
// #3864 — MessengerTemplateOptionsValidator stays internal (an implementation detail of the module's
// own wiring, like MessengerWebhookProcessor); its tests live in the matching Infrastructure suite.
[assembly: InternalsVisibleTo("FlowOS.Tests.Unit.Messenger.Infrastructure")]

namespace FlowOS.Modules.Messenger.Infrastructure;

public sealed class MessengerInfrastructureAssemblyMarker;
