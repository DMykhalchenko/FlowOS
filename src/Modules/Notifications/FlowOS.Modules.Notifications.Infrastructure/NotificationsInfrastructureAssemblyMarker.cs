// SPDX-License-Identifier: Apache-2.0
using System.Runtime.CompilerServices;

// #4124 — SmtpEmailSender.BuildMailMessage stays internal (an implementation detail of the sender); its
// tests live in the matching Infrastructure suite.
[assembly: InternalsVisibleTo("FlowOS.Tests.Unit.Notifications.Infrastructure")]

namespace FlowOS.Modules.Notifications.Infrastructure;

public sealed class NotificationsInfrastructureAssemblyMarker;
