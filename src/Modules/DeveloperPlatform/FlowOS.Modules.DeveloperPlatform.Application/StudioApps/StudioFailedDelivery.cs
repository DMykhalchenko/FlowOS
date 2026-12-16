// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Application.StudioApps;

public sealed record StudioFailedDelivery(string EventName, DateTimeOffset FailedAt);
