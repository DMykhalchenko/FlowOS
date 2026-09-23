// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record MovePractitionerProfileOnMergeCommand(Guid SurvivorAccountId, Guid RetiredAccountId);
