// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.ValueObjects;

namespace FlowOS.Modules.Integrations.Domain.Events;

public sealed record TenantIntegrationActivated(
    TenantIntegrationId TenantIntegrationId,
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    DateTimeOffset OccurredAt);

public sealed record TenantIntegrationDeactivated(
    TenantIntegrationId TenantIntegrationId,
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    DateTimeOffset OccurredAt);

public sealed record TenantIntegrationErrorRecorded(
    TenantIntegrationId TenantIntegrationId,
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    string ErrorMessage,
    DateTimeOffset OccurredAt);

// The connection itself is fine; the most recent capability-level sync attempt failed and is retrying
// asynchronously. Distinct from Error (TenantIntegrationErrorRecorded), which means the connection is broken.
public sealed record TenantIntegrationDegraded(
    TenantIntegrationId TenantIntegrationId,
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    string Reason,
    DateTimeOffset OccurredAt);

public sealed record TenantIntegrationRecovered(
    TenantIntegrationId TenantIntegrationId,
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    DateTimeOffset OccurredAt);

// Per-item sync outcome (e.g. one calendar event for one session) — distinct granularity from the
// docs/domain/events.md IntegrationSyncCompleted/Failed pair, which describe a batch/window sync and
// are not implemented in code. ExternalItemId is provider-agnostic (e.g. a Google Calendar event id).
public sealed record TenantIntegrationSyncCompleted(
    TenantIntegrationId TenantIntegrationId,
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    Guid SessionId,
    string ExternalItemId,
    DateTimeOffset OccurredAt);

public sealed record TenantIntegrationSyncFailed(
    TenantIntegrationId TenantIntegrationId,
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    Guid SessionId,
    string ErrorMessage,
    DateTimeOffset OccurredAt);
